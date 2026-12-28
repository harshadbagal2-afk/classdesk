using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Academics;
using ClassDesk.Application.Features.Attendance;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Homework;
using ClassDesk.Application.Features.Leaves;
using ClassDesk.Application.Features.Materials;
using ClassDesk.Application.Features.Notices;
using ClassDesk.Domain.Enums;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

public sealed class Phase4IntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Homework_Post_Submit_Grade_And_DownloadAttachment_Work()
    {
        var teacher = await AuthenticatedClientAsync("teacher1@classdesk.school");
        var years = (await teacher.GetFromJsonAsync<ApiResponse<List<AcademicYearDto>>>("/api/v1/academics/years", JsonOpts))!.Data!;
        var year = years.Single(y => y.IsActive);
        var classes = (await teacher.GetFromJsonAsync<ApiResponse<List<ClassRoomDto>>>("/api/v1/academics/classes", JsonOpts))!.Data!;
        var sec9A = classes.First(c => c.Name == "Grade 9").Sections.First();
        var subjects = (await teacher.GetFromJsonAsync<ApiResponse<List<SubjectDto>>>("/api/v1/academics/subjects", JsonOpts))!.Data!;
        var math = subjects.First(s => s.Code == "MATH");

        using var hwForm = new MultipartFormDataContent();
        hwForm.Add(new StringContent(year.Id.ToString()), "academicYearId");
        hwForm.Add(new StringContent(sec9A.Id.ToString()), "sectionId");
        hwForm.Add(new StringContent(math.Id.ToString()), "subjectId");
        hwForm.Add(new StringContent("Algebra Worksheet 1"), "title");
        hwForm.Add(new StringContent("Solve questions 1-10."), "description");
        hwForm.Add(new StringContent(DateTime.UtcNow.AddDays(3).ToString("O")), "dueAtUtc");
        hwForm.Add(new StringContent("20"), "maxMarks");
        var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes("Worksheet content"));
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("text/plain");
        hwForm.Add(fileContent, "file", "worksheet.txt");

        var createRes = await teacher.PostAsync("/api/v1/homework", hwForm);
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var hw = (await createRes.Content.ReadFromJsonAsync<ApiResponse<AssignmentDto>>(JsonOpts))!.Data!;
        hw.AttachmentId.Should().NotBeNull();

        // Student1 submits homework
        var student1 = await AuthenticatedClientAsync("student1@classdesk.school");
        var studentList = (await student1.GetFromJsonAsync<ApiResponse<List<AssignmentDto>>>("/api/v1/homework", JsonOpts))!.Data!;
        studentList.Should().Contain(a => a.Id == hw.Id && a.MyStatus == "PENDING");

        using var subForm = new MultipartFormDataContent();
        subForm.Add(new StringContent("My solved answers"), "answerText");
        var submitRes = await student1.PostAsync($"/api/v1/homework/{hw.Id}/submit", subForm);
        submitRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var submitted = (await submitRes.Content.ReadFromJsonAsync<ApiResponse<SubmissionRosterItemDto>>(JsonOpts))!.Data!;
        submitted.Status.Should().Be("SUBMITTED");
        submitted.SubmissionId.Should().NotBeNull();

        // Teacher downloads attachment & grades submission
        var downloaded = await student1.GetByteArrayAsync($"/api/v1/homework/attachments/{hw.AttachmentId}");
        Encoding.UTF8.GetString(downloaded).Should().Be("Worksheet content");

        var gradeRes = await teacher.PostAsJsonAsync($"/api/v1/homework/submissions/{submitted.SubmissionId}/grade",
            new GradeSubmissionRequest(18m, "Clean work!"));
        gradeRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var graded = (await gradeRes.Content.ReadFromJsonAsync<ApiResponse<SubmissionRosterItemDto>>(JsonOpts))!.Data!;
        graded.Status.Should().Be("GRADED");
        graded.MarksObtained.Should().Be(18m);
    }

    [Fact]
    public async Task Notices_Calendar_Materials_And_LeaveAutoAttendance_Work()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var years = (await admin.GetFromJsonAsync<ApiResponse<List<AcademicYearDto>>>("/api/v1/academics/years", JsonOpts))!.Data!;
        var year = years.Single(y => y.IsActive);
        var classes = (await admin.GetFromJsonAsync<ApiResponse<List<ClassRoomDto>>>("/api/v1/academics/classes", JsonOpts))!.Data!;
        var sec9A = classes.First(c => c.Name == "Grade 9").Sections.First();
        var subjects = (await admin.GetFromJsonAsync<ApiResponse<List<SubjectDto>>>("/api/v1/academics/subjects", JsonOpts))!.Data!;
        var math = subjects.First(s => s.Code == "MATH");

        // Targeted notice to Grade 9 A only
        using var nForm = new MultipartFormDataContent();
        nForm.Add(new StringContent("Grade 9A Lab Timing"), "title");
        nForm.Add(new StringContent("Lab starts at 11 AM tomorrow."), "body");
        nForm.Add(new StringContent("true"), "isPinned");
        nForm.Add(new StringContent(JsonSerializer.Serialize(new[] { new { targetType = "Section", targetValue = sec9A.Id.ToString() } })), "targetsJson");
        var noticeRes = await admin.PostAsync("/api/v1/notices", nForm);
        noticeRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var notice = (await noticeRes.Content.ReadFromJsonAsync<ApiResponse<NoticeDto>>(JsonOpts))!.Data!;

        // Student1 (9A) sees it & marks read; Student16 (10A) does NOT see it
        var student1 = await AuthenticatedClientAsync("student1@classdesk.school");
        var s1Notices = (await student1.GetFromJsonAsync<ApiResponse<List<NoticeDto>>>("/api/v1/notices/my", JsonOpts))!.Data!;
        s1Notices.Should().Contain(n => n.Id == notice.Id);
        (await student1.PostAsync($"/api/v1/notices/{notice.Id}/read", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var student16 = await AuthenticatedClientAsync("student16@classdesk.school");
        var s16Notices = (await student16.GetFromJsonAsync<ApiResponse<List<NoticeDto>>>("/api/v1/notices/my", JsonOpts))!.Data!;
        s16Notices.Should().NotContain(n => n.Id == notice.Id);

        // Study material video link
        using var mForm = new MultipartFormDataContent();
        mForm.Add(new StringContent(year.Id.ToString()), "academicYearId");
        mForm.Add(new StringContent(sec9A.Id.ToString()), "sectionId");
        mForm.Add(new StringContent(math.Id.ToString()), "subjectId");
        mForm.Add(new StringContent("Linear Equations Intro"), "title");
        mForm.Add(new StringContent("VideoLink"), "type");
        mForm.Add(new StringContent("https://example.com/video"), "externalUrl");
        (await admin.PostAsync("/api/v1/materials", mForm)).StatusCode.Should().Be(HttpStatusCode.Created);

        // Leave request submitted by Student1 -> Approved by Admin -> Marks Attendance = Leave automatically!
        var leaveDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5);
        var leaveRes = await student1.PostAsJsonAsync("/api/v1/leaves",
            new CreateLeaveRequest(null, leaveDate, leaveDate, "Family function"));
        leaveRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var leave = (await leaveRes.Content.ReadFromJsonAsync<ApiResponse<LeaveRequestDto>>(JsonOpts))!.Data!;

        var reviewRes = await admin.PostAsJsonAsync($"/api/v1/leaves/{leave.Id}/review",
            new ReviewLeaveRequest(Approve: true, ReviewNote: "Approved"));
        reviewRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var summary = (await student1.GetFromJsonAsync<ApiResponse<StudentAttendanceSummaryDto>>("/api/v1/attendance/my-summary", JsonOpts))!.Data!;
        summary.Calendar.Should().Contain(c => c.Date == leaveDate && c.Status == AttendanceStatus.Leave);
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
