using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Academics;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Marks;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

public sealed class Phase5IntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Marks_SaveSheet_CalculateRanks_And_GeneratePdfReportCards_Work()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var years = (await admin.GetFromJsonAsync<ApiResponse<List<AcademicYearDto>>>("/api/v1/academics/years", JsonOpts))!.Data!;
        var year = years.Single(y => y.IsActive);
        var classes = (await admin.GetFromJsonAsync<ApiResponse<List<ClassRoomDto>>>("/api/v1/academics/classes", JsonOpts))!.Data!;
        var sec9A = classes.First(c => c.Name == "Grade 9").Sections.First();
        var subjects = (await admin.GetFromJsonAsync<ApiResponse<List<SubjectDto>>>("/api/v1/academics/subjects", JsonOpts))!.Data!;
        var sci = subjects.First(s => s.Code == "SCI");
        var examTypes = (await admin.GetFromJsonAsync<ApiResponse<List<ExamTypeDto>>>($"/api/v1/marks/exam-types?academicYearId={year.Id}", JsonOpts))!.Data!;
        var midTerm = examTypes.First(e => e.Name == "Mid-Term");

        var sheet = (await admin.GetFromJsonAsync<ApiResponse<List<MarkSheetRowDto>>>(
            $"/api/v1/marks/sheet?academicYearId={year.Id}&examTypeId={midTerm.Id}&sectionId={sec9A.Id}&subjectId={sci.Id}", JsonOpts))!.Data!;
        sheet.Should().HaveCountGreaterThanOrEqualTo(15);

        // Enter Science marks for all students
        var saveRes = await admin.PostAsJsonAsync("/api/v1/marks/sheet", new SaveMarkSheetRequest(
            year.Id, midTerm.Id, sec9A.Id, sci.Id, 100m,
            sheet.Select((s, idx) => new MarkEntryInput(s.StudentId, idx == 0 ? 96m : 70m + (idx % 20), IsAbsent: false, "Good")).ToList()));
        saveRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // Results include totals, percentage, rank, pass/fail
        var results = (await admin.GetFromJsonAsync<ApiResponse<List<SectionResultRowDto>>>(
            $"/api/v1/marks/section-results?academicYearId={year.Id}&examTypeId={midTerm.Id}&sectionId={sec9A.Id}", JsonOpts))!.Data!;
        results.Should().NotBeEmpty();
        results.First().Rank.Should().Be(1);

        // Single student PDF report card starts with %PDF-
        var firstStudentId = results.First().StudentId;
        var singlePdf = await admin.GetByteArrayAsync(
            $"/api/v1/marks/report-card/student/{firstStudentId}?academicYearId={year.Id}&examTypeId={midTerm.Id}");
        Encoding.ASCII.GetString(singlePdf.Take(5).ToArray()).Should().Be("%PDF-");

        // Whole class combined PDF report card
        var batchPdf = await admin.GetByteArrayAsync(
            $"/api/v1/marks/report-card/section/{sec9A.Id}?academicYearId={year.Id}&examTypeId={midTerm.Id}");
        Encoding.ASCII.GetString(batchPdf.Take(5).ToArray()).Should().Be("%PDF-");
        batchPdf.Length.Should().BeGreaterThan(singlePdf.Length);

        // Student self-service results endpoint
        var student = await AuthenticatedClientAsync("student1@classdesk.school");
        var myResults = (await student.GetFromJsonAsync<ApiResponse<StudentProgressDto>>("/api/v1/marks/my-results", JsonOpts))!.Data!;
        myResults.ExamResults.Should().NotBeEmpty();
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
