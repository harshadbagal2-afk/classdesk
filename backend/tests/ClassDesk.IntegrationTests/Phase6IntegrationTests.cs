using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Academics;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Exams;
using ClassDesk.Application.Features.Marks;
using ClassDesk.Domain.Enums;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

public sealed class Phase6IntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task OnlineExam_FullLifecycle_Approval_Resume_AntiCheat_ManualGrade_MarksSync_And_Analytics_Work()
    {
        var teacher = await AuthenticatedClientAsync("teacher1@classdesk.school");
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var student = await AuthenticatedClientAsync("student1@classdesk.school");

        var years = (await admin.GetFromJsonAsync<ApiResponse<List<AcademicYearDto>>>("/api/v1/academics/years", JsonOpts))!.Data!;
        var year = years.Single(y => y.IsActive);
        var classes = (await admin.GetFromJsonAsync<ApiResponse<List<ClassRoomDto>>>("/api/v1/academics/classes", JsonOpts))!.Data!;
        var sec9A = classes.First(c => c.Name == "Grade 9").Sections.First();
        var subjects = (await admin.GetFromJsonAsync<ApiResponse<List<SubjectDto>>>("/api/v1/academics/subjects", JsonOpts))!.Data!;
        var comp = subjects.First(s => s.Code == "COMP");
        var examTypes = (await admin.GetFromJsonAsync<ApiResponse<List<ExamTypeDto>>>($"/api/v1/marks/exam-types?academicYearId={year.Id}", JsonOpts))!.Data!;
        var unitTest = examTypes.First(e => e.Name == "Unit Test");

        // 1. Add MCQ + Short Answer to Question Bank
        using var mcqForm = new MultipartFormDataContent();
        mcqForm.Add(new StringContent(comp.Id.ToString()), "subjectId");
        mcqForm.Add(new StringContent("SingleChoice"), "type");
        mcqForm.Add(new StringContent("What does HTTP stand for?"), "prompt");
        mcqForm.Add(new StringContent("5"), "defaultMarks");
        mcqForm.Add(new StringContent("1"), "defaultNegativeMarks");
        mcqForm.Add(new StringContent(JsonSerializer.Serialize(new[]
        {
            new { text = "HyperText Transfer Protocol", isCorrect = true },
            new { text = "High Transfer Text Pipe", isCorrect = false }
        })), "optionsJson");
        var mcqRes = await teacher.PostAsync("/api/v1/exams/questions", mcqForm);
        mcqRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var mcq = (await mcqRes.Content.ReadFromJsonAsync<ApiResponse<QuestionDto>>(JsonOpts))!.Data!;

        using var saForm = new MultipartFormDataContent();
        saForm.Add(new StringContent(comp.Id.ToString()), "subjectId");
        saForm.Add(new StringContent("ShortAnswer"), "type");
        saForm.Add(new StringContent("Explain RAM vs ROM."), "prompt");
        saForm.Add(new StringContent("5"), "defaultMarks");
        saForm.Add(new StringContent("0"), "defaultNegativeMarks");
        saForm.Add(new StringContent("[]"), "optionsJson");
        var saRes = await teacher.PostAsync("/api/v1/exams/questions", saForm);
        saRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var sa = (await saRes.Content.ReadFromJsonAsync<ApiResponse<QuestionDto>>(JsonOpts))!.Data!;

        // 2. Teacher creates exam -> PendingApproval (since exam.requireAdminApproval = true)
        var createRes = await teacher.PostAsJsonAsync("/api/v1/exams", new CreateExamRequest(
            year.Id, unitTest.Id, sec9A.Id, comp.Id,
            "CS Online Quiz", "No switching tabs.",
            DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddHours(2),
            DurationMinutes: 30, PassingMarks: 4m, NegativeMarkingEnabled: true,
            ShuffleQuestions: true, ShuffleOptions: true, MaxViolationsBeforeAutoSubmit: 2,
            Questions: [new ExamQuestionInput(mcq.Id, 5m, 1m), new ExamQuestionInput(sa.Id, 5m, 0m)]));
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var exam = (await createRes.Content.ReadFromJsonAsync<ApiResponse<ExamSummaryDto>>(JsonOpts))!.Data!;
        exam.Status.Should().Be(ExamStatus.PendingApproval);

        // 3. Admin approves -> Published
        var approveRes = await admin.PostAsync($"/api/v1/exams/{exam.Id}/approve", null);
        approveRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // 4. Student starts exam -> resume keeps same attemptId & order -> anti-cheat triggers auto-submit at 2 violations
        var start1 = (await (await student.PostAsync($"/api/v1/exams/{exam.Id}/start", null))
            .Content.ReadFromJsonAsync<ApiResponse<StartExamResponse>>(JsonOpts))!.Data!;
        start1.Resumed.Should().BeFalse();

        // Save answer for MCQ (correct option)
        var qMcq = start1.Questions.First(q => q.Type == QuestionType.SingleChoice);
        var rightOpt = qMcq.Options.First(o => o.Text == "HyperText Transfer Protocol");
        (await student.PostAsJsonAsync($"/api/v1/exams/attempts/{start1.AttemptId}/answer",
            new SaveAnswerRequest(qMcq.ExamQuestionId, [rightOpt.Id], null, false))).StatusCode.Should().Be(HttpStatusCode.OK);

        // Resume check after simulated app crash
        var resume = (await (await student.PostAsync($"/api/v1/exams/{exam.Id}/start", null))
            .Content.ReadFromJsonAsync<ApiResponse<StartExamResponse>>(JsonOpts))!.Data!;
        resume.Resumed.Should().BeTrue();
        resume.AttemptId.Should().Be(start1.AttemptId);
        resume.Questions.Select(q => q.ExamQuestionId).Should().Equal(start1.Questions.Select(q => q.ExamQuestionId));

        // 2 violations -> auto-submit!
        var v1 = (await (await student.PostAsJsonAsync($"/api/v1/exams/attempts/{start1.AttemptId}/violation",
            new LogViolationRequest(ViolationType.AppBackground, "Switched app"))).Content.ReadFromJsonAsync<ApiResponse<LogViolationResponse>>(JsonOpts))!.Data!;
        v1.AutoSubmitted.Should().BeFalse();

        var v2 = (await (await student.PostAsJsonAsync($"/api/v1/exams/attempts/{start1.AttemptId}/violation",
            new LogViolationRequest(ViolationType.Screenshot, "Captured screen"))).Content.ReadFromJsonAsync<ApiResponse<LogViolationResponse>>(JsonOpts))!.Data!;
        v2.AutoSubmitted.Should().BeTrue();

        // Duplicate attempt blocked
        (await student.PostAsync($"/api/v1/exams/{exam.Id}/start", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Teacher manually grades ShortAnswer -> FinalScore = 5 (auto) + 4 (manual) = 9 -> auto-published to MarkEntry!
        var qSa = start1.Questions.First(q => q.Type == QuestionType.ShortAnswer);
        var gradeRes = await teacher.PostAsJsonAsync($"/api/v1/exams/attempts/{start1.AttemptId}/grade",
            new ManualGradeRequest([new ManualGradeItem(qSa.ExamQuestionId, 4m, "Good explanation")]));
        gradeRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var graded = (await gradeRes.Content.ReadFromJsonAsync<ApiResponse<AttemptSubmitResultDto>>(JsonOpts))!.Data!;
        graded.AutoScore.Should().Be(5m);
        graded.ManualScore.Should().Be(4m);
        graded.FinalScore.Should().Be(9m);

        // Confirm synced straight into Marks module!
        var myMarks = (await student.GetFromJsonAsync<ApiResponse<StudentProgressDto>>("/api/v1/marks/my-results", JsonOpts))!.Data!;
        myMarks.ExamResults.SelectMany(g => g.Subjects).Should().Contain(s => s.SubjectId == comp.Id && s.MarksObtained == 9m);

        // Analytics works
        var analytics = (await teacher.GetFromJsonAsync<ApiResponse<ExamAnalyticsDto>>($"/api/v1/exams/{exam.Id}/analytics", JsonOpts))!.Data!;
        analytics.AttemptCount.Should().Be(1);
        analytics.AverageScore.Should().Be(9m);
        analytics.PassPercentage.Should().Be(100m);
    }

    private async Task<HttpClient> AuthenticatedClientAsync(string email)
    {
        var client = factory.CreateClient();
        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, DatabaseSeeder.DemoPassword));
        loginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = (await loginRes.Content.ReadFromJsonAsync<ApiResponse<AuthTokenResponse>>(JsonOpts))!.Data!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
