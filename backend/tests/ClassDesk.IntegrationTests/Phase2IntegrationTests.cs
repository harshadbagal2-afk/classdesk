using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Academics;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Students;
using ClassDesk.Application.Features.Teachers;
using ClassDesk.Domain.Enums;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

public sealed class Phase2IntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Academics_Years_Classes_Sections_Subjects_Assignments_And_Promotion_Work()
    {
        var client = await AuthenticatedClientAsync("admin@classdesk.school");

        // Create new year and activate it -> only one active year remains
        var newYearRes = await client.PostAsJsonAsync("/api/v1/academics/years",
            new SaveAcademicYearRequest("2027-28", new DateOnly(2027, 4, 1), new DateOnly(2028, 3, 31), SetActive: false));
        newYearRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var nextYear = (await newYearRes.Content.ReadFromJsonAsync<ApiResponse<AcademicYearDto>>(JsonOpts))!.Data!;

        var yearsBefore = (await client.GetFromJsonAsync<ApiResponse<List<AcademicYearDto>>>("/api/v1/academics/years", JsonOpts))!.Data!;
        var activeYear = yearsBefore.Single(y => y.IsActive);

        // Create Class + Section + Subject + Mapping
        var clsRes = await client.PostAsJsonAsync("/api/v1/academics/classes", new SaveClassRoomRequest("Grade 11", 11));
        clsRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var cls = (await clsRes.Content.ReadFromJsonAsync<ApiResponse<ClassRoomDto>>(JsonOpts))!.Data!;

        var secRes = await client.PostAsJsonAsync("/api/v1/academics/sections", new SaveSectionRequest(cls.Id, "A", 40, null));
        secRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var sec11A = (await secRes.Content.ReadFromJsonAsync<ApiResponse<SectionSummaryDto>>(JsonOpts))!.Data!;

        var subRes = await client.PostAsJsonAsync("/api/v1/academics/subjects", new SaveSubjectRequest("PHY11", "Physics XI"));
        subRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var subject = (await subRes.Content.ReadFromJsonAsync<ApiResponse<SubjectDto>>(JsonOpts))!.Data!;

        var mapRes = await client.PostAsJsonAsync("/api/v1/academics/class-subjects",
            new SaveClassSubjectRequest(activeYear.Id, cls.Id, subject.Id));
        mapRes.StatusCode.Should().Be(HttpStatusCode.Created);

        // Promote 1 student from active year to 2027-28 Grade 11 A
        var students = (await client.GetFromJsonAsync<ApiResponse<PagedResult<StudentListItemDto>>>(
            $"/api/v1/students?academicYearId={activeYear.Id}&pageSize=5", JsonOpts))!.Data!.Items;

        var promoteRes = await client.PostAsJsonAsync("/api/v1/academics/promote-students",
            new PromoteStudentsRequest(activeYear.Id, nextYear.Id,
                [new PromoteStudentItem(students[0].Id, EnrollmentStatus.Promoted, sec11A.Id, "01")]));
        promoteRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var promoteResult = (await promoteRes.Content.ReadFromJsonAsync<ApiResponse<PromoteStudentsResult>>(JsonOpts))!.Data!;
        promoteResult.PromotedCount.Should().Be(1);

        // Activate next year and confirm single-active invariant
        (await client.PostAsync($"/api/v1/academics/years/{nextYear.Id}/activate", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var yearsAfter = (await client.GetFromJsonAsync<ApiResponse<List<AcademicYearDto>>>("/api/v1/academics/years", JsonOpts))!.Data!;
        yearsAfter.Count(y => y.IsActive).Should().Be(1);
        yearsAfter.Single(y => y.IsActive).Id.Should().Be(nextYear.Id);

        // Re-activate original year so other tests see 2026-27 active
        await client.PostAsync($"/api/v1/academics/years/{activeYear.Id}/activate", null);
    }

    [Fact]
    public async Task Students_Create_ImportCsv_DryRun_And_Export_Work()
    {
        var client = await AuthenticatedClientAsync("admin@classdesk.school");
        var years = (await client.GetFromJsonAsync<ApiResponse<List<AcademicYearDto>>>("/api/v1/academics/years", JsonOpts))!.Data!;
        var activeYear = years.Single(y => y.IsActive);
        var classes = (await client.GetFromJsonAsync<ApiResponse<List<ClassRoomDto>>>("/api/v1/academics/classes", JsonOpts))!.Data!;
        var sec9A = classes.First(c => c.Name == "Grade 9").Sections.First(s => s.Name == "A");

        // Create student manually with auto admission # and parent
        var createRes = await client.PostAsJsonAsync("/api/v1/students", new SaveStudentRequest(
            AdmissionNumber: null,
            FullName: "Ishaan Mehta",
            Email: "ishaan.mehta@classdesk.school",
            Phone: "+919870000001",
            TemporaryPassword: null,
            Gender: Gender.Male,
            DateOfBirth: new DateOnly(2012, 8, 12),
            Address: "Baner, Pune",
            EmergencyContact: "+919870000999",
            AcademicYearId: activeYear.Id,
            SectionId: sec9A.Id,
            RollNumber: "91",
            ParentName: "Vivek Mehta",
            ParentPhone: "+919870000998",
            ParentEmail: "vivek.mehta@example.com",
            ParentRelation: "Father"));
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = (await createRes.Content.ReadFromJsonAsync<ApiResponse<StudentDetailDto>>(JsonOpts))!.Data!;
        created.AdmissionNumber.Should().StartWith("ADM-2026-");
        created.MustChangePassword.Should().BeTrue();
        created.Parents.Should().ContainSingle(p => p.FullName == "Vivek Mehta");

        // Bulk CSV import with 1 valid row + 1 invalid row (missing class)
        var csv = new StringBuilder()
            .AppendLine("AdmissionNumber,FullName,Email,Phone,Gender,DateOfBirth,ClassName,SectionName,RollNumber,Address,ParentName,ParentPhone,ParentEmail,ParentRelation")
            .AppendLine(",Riya Kapoor,riya.kapoor@classdesk.school,+919870000002,Female,2012-03-10,Grade 9,A,92,Pune,Suresh Kapoor,+919870000888,,Father")
            .AppendLine(",Bad Row,bad.row@classdesk.school,+919870000003,Other,invalid-date,Grade 99,Z,93,Pune,,,,")
            .ToString();

        // Dry run first
        using var dryForm = new MultipartFormDataContent();
        dryForm.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "students.csv");
        dryForm.Add(new StringContent(activeYear.Id.ToString()), "academicYearId");
        dryForm.Add(new StringContent("true"), "dryRun");

        var dryRes = await client.PostAsync("/api/v1/students/import", dryForm);
        dryRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var dryPayload = (await dryRes.Content.ReadFromJsonAsync<ApiResponse<StudentImportResult>>(JsonOpts))!.Data!;
        dryPayload.ImportedCount.Should().Be(1);
        dryPayload.FailedCount.Should().Be(1);
        dryPayload.DryRun.Should().BeTrue();

        // Commit import
        using var realForm = new MultipartFormDataContent();
        realForm.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "students.csv");
        realForm.Add(new StringContent(activeYear.Id.ToString()), "academicYearId");
        realForm.Add(new StringContent("false"), "dryRun");

        var importRes = await client.PostAsync("/api/v1/students/import", realForm);
        importRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var importPayload = (await importRes.Content.ReadFromJsonAsync<ApiResponse<StudentImportResult>>(JsonOpts))!.Data!;
        importPayload.ImportedCount.Should().Be(1);
        importPayload.Errors.Should().NotBeEmpty();

        // Template & Export return non-empty xlsx bytes
        var templateBytes = await client.GetByteArrayAsync("/api/v1/students/import/template");
        templateBytes.Length.Should().BeGreaterThan(2000);

        var exportBytes = await client.GetByteArrayAsync("/api/v1/students/export");
        exportBytes.Length.Should().BeGreaterThan(2000);
    }

    [Fact]
    public async Task Teachers_Crud_And_Rbac_Enforced()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var createRes = await admin.PostAsJsonAsync("/api/v1/teachers", new SaveTeacherRequest(
            EmployeeCode: null,
            FullName: "Kavita Rao",
            Email: "kavita.rao@classdesk.school",
            Phone: "+919870001111",
            TemporaryPassword: null,
            Qualification: "M.A., B.Ed.",
            JoinedOn: new DateOnly(2026, 6, 1)));
        createRes.StatusCode.Should().Be(HttpStatusCode.Created);

        // Accountant cannot create teachers or students
        var accountant = await AuthenticatedClientAsync("accountant@classdesk.school");
        (await accountant.PostAsJsonAsync("/api/v1/teachers", new SaveTeacherRequest(
            null, "Nope", "nope@classdesk.school", "+919870001112", null, null, new DateOnly(2026, 6, 1))))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Student cannot even list all students
        var student = await AuthenticatedClientAsync("student1@classdesk.school");
        (await student.GetAsync("/api/v1/students")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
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
