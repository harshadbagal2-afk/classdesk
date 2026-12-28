using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Academics;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Dashboard;
using ClassDesk.Application.Features.Exams;
using ClassDesk.Application.Features.Fees;
using ClassDesk.Application.Features.Homework;
using ClassDesk.Application.Features.Leaves;
using ClassDesk.Application.Features.Marks;
using ClassDesk.Application.Features.Mobile;
using ClassDesk.Application.Features.Notices;
using ClassDesk.Application.Features.Notifications;
using ClassDesk.Application.Features.Students;
using ClassDesk.Domain.Enums;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

public sealed class M0HardeningIntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task Teacher_IsStrictlyIsolated_ToAssignedSections_Subjects_And_Notices()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var teacher1 = await AuthenticatedClientAsync("teacher1@classdesk.school");

        var years = (await admin.GetFromJsonAsync<ApiResponse<List<AcademicYearDto>>>("/api/v1/academics/years", JsonOpts))!.Data!;
        var year = years.Single(y => y.IsActive);
        var classes = (await admin.GetFromJsonAsync<ApiResponse<List<ClassRoomDto>>>("/api/v1/academics/classes", JsonOpts))!.Data!;
        var sec9A = classes.First(c => c.Name == "Grade 9").Sections.First();
        var sec10A = classes.First(c => c.Name == "Grade 10").Sections.First();
        var subjects = (await admin.GetFromJsonAsync<ApiResponse<List<SubjectDto>>>("/api/v1/academics/subjects", JsonOpts))!.Data!;
        var math = subjects.First(s => s.Code == "MATH");
        var hist = subjects.First(s => s.Code == "HIST");
        var examTypes = (await admin.GetFromJsonAsync<ApiResponse<List<ExamTypeDto>>>($"/api/v1/marks/exam-types?academicYearId={year.Id}", JsonOpts))!.Data!;
        var unitTest = examTypes.First();

        // Create an isolated section "Grade 8 A" + student (no teacher assigned!)
        var g8ClassRes = await admin.PostAsJsonAsync("/api/v1/academics/classes", new SaveClassRoomRequest("Grade 8", 8));
        g8ClassRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var g8Class = (await g8ClassRes.Content.ReadFromJsonAsync<ApiResponse<ClassRoomDto>>(JsonOpts))!.Data!;

        var g8SecRes = await admin.PostAsJsonAsync("/api/v1/academics/sections", new SaveSectionRequest(g8Class.Id, "A", 30, null));
        g8SecRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var g8Sec = (await g8SecRes.Content.ReadFromJsonAsync<ApiResponse<SectionSummaryDto>>(JsonOpts))!.Data!;

        var g8StuRes = await admin.PostAsJsonAsync("/api/v1/students", new SaveStudentRequest(
            AdmissionNumber: null,
            FullName: "Isolated Grade8 Student",
            Email: "grade8iso@classdesk.school",
            Phone: null,
            TemporaryPassword: DatabaseSeeder.DemoPassword,
            Gender: Gender.Male,
            DateOfBirth: new DateOnly(2013, 5, 10),
            Address: "Test Street",
            EmergencyContact: null,
            AcademicYearId: year.Id,
            SectionId: g8Sec.Id,
            RollNumber: "1"));
        g8StuRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var g8Student = (await g8StuRes.Content.ReadFromJsonAsync<ApiResponse<StudentDetailDto>>(JsonOpts))!.Data!;

        // Admin can view Grade 8 A student; teacher1 MUST NOT
        (await admin.GetAsync($"/api/v1/students/{g8Student.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await teacher1.GetAsync($"/api/v1/students/{g8Student.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var t1Students = (await teacher1.GetFromJsonAsync<ApiResponse<PagedResult<StudentListItemDto>>>("/api/v1/students?pageSize=100", JsonOpts))!.Data!.Items;
        t1Students.Should().NotContain(s => s.Id == g8Student.Id);

        // Homework scope: forbidden on Grade 8 A
        (await teacher1.GetAsync($"/api/v1/homework?sectionId={g8Sec.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using (var hwForm = new MultipartFormDataContent())
        {
            hwForm.Add(new StringContent(year.Id.ToString()), "academicYearId");
            hwForm.Add(new StringContent(g8Sec.Id.ToString()), "sectionId");
            hwForm.Add(new StringContent(math.Id.ToString()), "subjectId");
            hwForm.Add(new StringContent("Unauthorized HW"), "title");
            hwForm.Add(new StringContent("Should fail"), "description");
            hwForm.Add(new StringContent(DateTime.UtcNow.AddDays(2).ToString("O")), "dueAtUtc");
            (await teacher1.PostAsync("/api/v1/homework", hwForm)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        // Study Material scope: forbidden on Grade 8 A
        using (var mForm = new MultipartFormDataContent())
        {
            mForm.Add(new StringContent(year.Id.ToString()), "academicYearId");
            mForm.Add(new StringContent(g8Sec.Id.ToString()), "sectionId");
            mForm.Add(new StringContent(math.Id.ToString()), "subjectId");
            mForm.Add(new StringContent("Unauthorized Video"), "title");
            mForm.Add(new StringContent("VideoLink"), "type");
            mForm.Add(new StringContent("https://example.com/v"), "externalUrl");
            (await teacher1.PostAsync("/api/v1/materials", mForm)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        // Marks scope: forbidden on Grade 8 A AND forbidden on unassigned subject (10A + HIST)
        (await teacher1.GetAsync($"/api/v1/marks/sheet?academicYearId={year.Id}&examTypeId={unitTest.Id}&sectionId={g8Sec.Id}&subjectId={math.Id}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await teacher1.GetAsync($"/api/v1/marks/sheet?academicYearId={year.Id}&examTypeId={unitTest.Id}&sectionId={sec10A.Id}&subjectId={hist.Id}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await teacher1.GetAsync($"/api/v1/marks/report-card/student/{g8Student.Id}?academicYearId={year.Id}&examTypeId={unitTest.Id}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Attendance read scope: forbidden on Grade 8 A
        var todayStr = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");
        (await teacher1.GetAsync($"/api/v1/attendance/session?sectionId={g8Sec.Id}&date={todayStr}&mode=Daily"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Exam scope: forbidden on Grade 8 A
        using (var qForm = new MultipartFormDataContent())
        {
            qForm.Add(new StringContent(math.Id.ToString()), "subjectId");
            qForm.Add(new StringContent("TrueFalse"), "type");
            qForm.Add(new StringContent("Is 2+2=4?"), "prompt");
            qForm.Add(new StringContent("1"), "defaultMarks");
            qForm.Add(new StringContent("0"), "defaultNegativeMarks");
            qForm.Add(new StringContent(JsonSerializer.Serialize(new[]
            {
                new { text = "True", isCorrect = true },
                new { text = "False", isCorrect = false }
            })), "optionsJson");
            var qRes = await teacher1.PostAsync("/api/v1/exams/questions", qForm);
            qRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var q = (await qRes.Content.ReadFromJsonAsync<ApiResponse<QuestionDto>>(JsonOpts))!.Data!;

            var exRes = await teacher1.PostAsJsonAsync("/api/v1/exams", new CreateExamRequest(
                year.Id, unitTest.Id, g8Sec.Id, math.Id, "Blocked Exam", null,
                DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), 30, 1m, false, false, false, 3,
                [new ExamQuestionInput(q.Id, 1m, 0m)]));
            exRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        // Notice scope: teacher CANNOT post to All, Role, or unassigned Section; CAN post to assigned Section (9A)
        async Task<HttpStatusCode> PostNoticeAsync(object[] targets)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent("Scope Test"), "title");
            form.Add(new StringContent("Body text"), "body");
            form.Add(new StringContent("false"), "isPinned");
            form.Add(new StringContent(JsonSerializer.Serialize(targets)), "targetsJson");
            return (await teacher1.PostAsync("/api/v1/notices", form)).StatusCode;
        }

        (await PostNoticeAsync([new { targetType = "All" }])).Should().Be(HttpStatusCode.Forbidden);
        (await PostNoticeAsync([new { targetType = "Role", targetValue = "STUDENT" }])).Should().Be(HttpStatusCode.Forbidden);
        (await PostNoticeAsync([new { targetType = "Section", targetValue = g8Sec.Id.ToString() }])).Should().Be(HttpStatusCode.Forbidden);
        (await PostNoticeAsync([new { targetType = "Section", targetValue = sec9A.Id.ToString() }])).Should().Be(HttpStatusCode.Created);

        // Leave scope: Grade 8 A student submits leave -> teacher1 cannot see or review it
        var leaveDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7);
        var adminLeaveRes = await admin.PostAsJsonAsync("/api/v1/leaves", new CreateLeaveRequest(g8Student.Id, leaveDate, leaveDate, "Dentist"));
        adminLeaveRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var g8Leave = (await adminLeaveRes.Content.ReadFromJsonAsync<ApiResponse<LeaveRequestDto>>(JsonOpts))!.Data!;

        var t1Leaves = (await teacher1.GetFromJsonAsync<ApiResponse<List<LeaveRequestDto>>>("/api/v1/leaves", JsonOpts))!.Data!;
        t1Leaves.Should().NotContain(l => l.Id == g8Leave.Id);
        (await teacher1.PostAsJsonAsync($"/api/v1/leaves/{g8Leave.Id}/review", new ReviewLeaveRequest(true, "Nope")))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Parent_And_Student_Endpoints_And_ReceiptAcl_WorkSafely()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var parent1 = await AuthenticatedClientAsync("parent1@classdesk.school");
        var parent2 = await AuthenticatedClientAsync("parent2@classdesk.school");
        var teacher1 = await AuthenticatedClientAsync("teacher1@classdesk.school");
        var student1 = await AuthenticatedClientAsync("student1@classdesk.school");

        var children1 = (await parent1.GetFromJsonAsync<ApiResponse<List<ParentChildDto>>>("/api/v1/parent/children", JsonOpts))!.Data!;
        var child9A = children1.First(c => c.ClassRoomName == "Grade 9");
        var children2 = (await parent2.GetFromJsonAsync<ApiResponse<List<ParentChildDto>>>("/api/v1/parent/children", JsonOpts))!.Data!;
        var unrelatedForP1 = children2.First().StudentId;

        // Parent sees Student-targeted notice for their child; other parent does NOT
        using (var nForm = new MultipartFormDataContent())
        {
            nForm.Add(new StringContent("Private Child Note"), "title");
            nForm.Add(new StringContent("Please sign the consent slip."), "body");
            nForm.Add(new StringContent("false"), "isPinned");
            nForm.Add(new StringContent(JsonSerializer.Serialize(new[]
            {
                new { targetType = "Student", targetValue = child9A.StudentId.ToString() }
            })), "targetsJson");
            var nr = await admin.PostAsync("/api/v1/notices", nForm);
            nr.StatusCode.Should().Be(HttpStatusCode.Created);
            var createdNotice = (await nr.Content.ReadFromJsonAsync<ApiResponse<NoticeDto>>(JsonOpts))!.Data!;

            (await parent1.GetFromJsonAsync<ApiResponse<List<NoticeDto>>>("/api/v1/notices/my", JsonOpts))!.Data!
                .Should().Contain(n => n.Id == createdNotice.Id);
            (await parent2.GetFromJsonAsync<ApiResponse<List<NoticeDto>>>("/api/v1/notices/my", JsonOpts))!.Data!
                .Should().NotContain(n => n.Id == createdNotice.Id);
        }

        // Parent timetable, homework, and report card PDF
        (await parent1.GetAsync($"/api/v1/parent/children/{child9A.StudentId}/timetable")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await parent1.GetAsync($"/api/v1/parent/children/{child9A.StudentId}/homework")).StatusCode.Should().Be(HttpStatusCode.OK);

        var childMarks = (await parent1.GetFromJsonAsync<ApiResponse<StudentProgressDto>>($"/api/v1/parent/children/{child9A.StudentId}/marks", JsonOpts))!.Data!;
        var examTypeId = childMarks.ExamResults.First().ExamTypeId;

        var childPdf = await parent1.GetByteArrayAsync($"/api/v1/parent/children/{child9A.StudentId}/report-card?examTypeId={examTypeId}");
        Encoding.ASCII.GetString(childPdf.Take(5).ToArray()).Should().Be("%PDF-");

        // Student self-service report card PDF
        var myPdf = await student1.GetByteArrayAsync($"/api/v1/marks/my-report-card?examTypeId={examTypeId}");
        Encoding.ASCII.GetString(myPdf.Take(5).ToArray()).Should().Be("%PDF-");

        // Parent forbidden on unrelated child across all new routes
        (await parent1.GetAsync($"/api/v1/parent/children/{unrelatedForP1}/timetable")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await parent1.GetAsync($"/api/v1/parent/children/{unrelatedForP1}/homework")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await parent1.GetAsync($"/api/v1/parent/children/{unrelatedForP1}/report-card?examTypeId={examTypeId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Receipt PDF ACL: parent1 allowed on own child's payment; parent2 & teacher1 blocked!
        var childFees = (await parent1.GetFromJsonAsync<ApiResponse<StudentFeeLedgerDto>>($"/api/v1/parent/children/{child9A.StudentId}/fees", JsonOpts))!.Data!;
        Guid paymentId;
        if (childFees.Payments.Count > 0)
        {
            paymentId = childFees.Payments[0].Id;
        }
        else
        {
            var payRes = await admin.PostAsJsonAsync("/api/v1/fees/payments/offline",
                new RecordOfflinePaymentRequest(child9A.StudentId, PaymentMode.Cash, 10000, null, "M0-TEST-RCP", null, null, null));
            payRes.StatusCode.Should().Be(HttpStatusCode.Created);
            paymentId = (await payRes.Content.ReadFromJsonAsync<ApiResponse<PaymentDto>>(JsonOpts))!.Data!.Id;
        }

        var rcpPdf = await parent1.GetByteArrayAsync($"/api/v1/fees/receipts/{paymentId}/pdf");
        Encoding.ASCII.GetString(rcpPdf.Take(5).ToArray()).Should().Be("%PDF-");
        (await parent2.GetAsync($"/api/v1/fees/receipts/{paymentId}/pdf")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await teacher1.GetAsync($"/api/v1/fees/receipts/{paymentId}/pdf")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AttachmentAcl_BlocksWrongSection_And_PreStartExamImages()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var teacher1 = await AuthenticatedClientAsync("teacher1@classdesk.school");
        var student1 = await AuthenticatedClientAsync("student1@classdesk.school");
        var student16 = await AuthenticatedClientAsync("student16@classdesk.school"); // Grade 10 A!
        var parent1 = await AuthenticatedClientAsync("parent1@classdesk.school");

        var years = (await admin.GetFromJsonAsync<ApiResponse<List<AcademicYearDto>>>("/api/v1/academics/years", JsonOpts))!.Data!;
        var year = years.Single(y => y.IsActive);
        var classes = (await admin.GetFromJsonAsync<ApiResponse<List<ClassRoomDto>>>("/api/v1/academics/classes", JsonOpts))!.Data!;
        var sec9A = classes.First(c => c.Name == "Grade 9").Sections.First();
        var subjects = (await admin.GetFromJsonAsync<ApiResponse<List<SubjectDto>>>("/api/v1/academics/subjects", JsonOpts))!.Data!;
        var math = subjects.First(s => s.Code == "MATH");
        var examTypes = (await admin.GetFromJsonAsync<ApiResponse<List<ExamTypeDto>>>($"/api/v1/marks/exam-types?academicYearId={year.Id}", JsonOpts))!.Data!;
        var unitTest = examTypes.First();

        // Homework attachment for Grade 9 A
        using var hwForm = new MultipartFormDataContent();
        hwForm.Add(new StringContent(year.Id.ToString()), "academicYearId");
        hwForm.Add(new StringContent(sec9A.Id.ToString()), "sectionId");
        hwForm.Add(new StringContent(math.Id.ToString()), "subjectId");
        hwForm.Add(new StringContent("ACL Homework"), "title");
        hwForm.Add(new StringContent("Check ACL"), "description");
        hwForm.Add(new StringContent(DateTime.UtcNow.AddDays(3).ToString("O")), "dueAtUtc");
        var txt = new ByteArrayContent(Encoding.UTF8.GetBytes("9A secret worksheet"));
        txt.Headers.ContentType = MediaTypeHeaderValue.Parse("text/plain");
        hwForm.Add(txt, "file", "secret9a.txt");

        var hw = (await (await teacher1.PostAsync("/api/v1/homework", hwForm))
            .Content.ReadFromJsonAsync<ApiResponse<AssignmentDto>>(JsonOpts))!.Data!;

        (await student1.GetAsync($"/api/v1/homework/attachments/{hw.AttachmentId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await parent1.GetAsync($"/api/v1/homework/attachments/{hw.AttachmentId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await student16.GetAsync($"/api/v1/homework/attachments/{hw.AttachmentId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Exam question image before exam StartsAtUtc -> MUST be blocked for students!
        using var qForm = new MultipartFormDataContent();
        qForm.Add(new StringContent(math.Id.ToString()), "subjectId");
        qForm.Add(new StringContent("SingleChoice"), "type");
        qForm.Add(new StringContent("Solve diagram question"), "prompt");
        qForm.Add(new StringContent("4"), "defaultMarks");
        qForm.Add(new StringContent("0"), "defaultNegativeMarks");
        qForm.Add(new StringContent(JsonSerializer.Serialize(new[]
        {
            new { text = "A", isCorrect = true },
            new { text = "B", isCorrect = false }
        })), "optionsJson");
        var pngHeader = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        pngHeader.Headers.ContentType = MediaTypeHeaderValue.Parse("image/png");
        qForm.Add(pngHeader, "image", "diagram.png");

        var qRes = await teacher1.PostAsync("/api/v1/exams/questions", qForm);
        qRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var q = (await qRes.Content.ReadFromJsonAsync<ApiResponse<QuestionDto>>(JsonOpts))!.Data!;
        q.ImageAttachmentId.Should().NotBeNull();

        var exRes = await teacher1.PostAsJsonAsync("/api/v1/exams", new CreateExamRequest(
            year.Id, unitTest.Id, sec9A.Id, math.Id, "Future Diagram Exam", null,
            DateTime.UtcNow.AddHours(3), DateTime.UtcNow.AddHours(5), 30, 2m, false, false, false, 3,
            [new ExamQuestionInput(q.Id, 4m, 0m)]));
        exRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var exam = (await exRes.Content.ReadFromJsonAsync<ApiResponse<ExamSummaryDto>>(JsonOpts))!.Data!;
        (await admin.PostAsync($"/api/v1/exams/{exam.Id}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Blocked for student before StartsAtUtc; allowed for teacher & admin!
        (await student1.GetAsync($"/api/v1/homework/attachments/{q.ImageAttachmentId}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await teacher1.GetAsync($"/api/v1/homework/attachments/{q.ImageAttachmentId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.GetAsync($"/api/v1/homework/attachments/{q.ImageAttachmentId}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task MobileHome_And_PendingApprovalsBadge_WorkForAllRoles_And_BlockAccountant()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var accountant = await AuthenticatedClientAsync("accountant@classdesk.school");
        var teacher1 = await AuthenticatedClientAsync("teacher1@classdesk.school");
        var parent1 = await AuthenticatedClientAsync("parent1@classdesk.school");
        var parent2 = await AuthenticatedClientAsync("parent2@classdesk.school");
        var student1 = await AuthenticatedClientAsync("student1@classdesk.school");

        var sHome = (await student1.GetFromJsonAsync<ApiResponse<MobileHomeResponse>>("/api/v1/mobile/home", JsonOpts))!.Data!;
        sHome.ActiveRole.Should().Be("STUDENT");
        sHome.AvailableRoles.Should().ContainSingle().Which.Should().Be("STUDENT");
        sHome.Student.Should().NotBeNull();
        (await student1.GetAsync("/api/v1/mobile/home?activeRole=ADMIN")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var tHome = (await teacher1.GetFromJsonAsync<ApiResponse<MobileHomeResponse>>("/api/v1/mobile/home", JsonOpts))!.Data!;
        tHome.ActiveRole.Should().Be("TEACHER");
        tHome.Teacher.Should().NotBeNull();

        var pHome = (await parent1.GetFromJsonAsync<ApiResponse<MobileHomeResponse>>("/api/v1/mobile/home", JsonOpts))!.Data!;
        pHome.ActiveRole.Should().Be("PARENT");
        pHome.Parent.Should().NotBeNull();
        pHome.Parent!.Children.Should().HaveCount(2);
        pHome.Parent.SelectedChild.Should().NotBeNull();

        var unrelatedChild = (await parent2.GetFromJsonAsync<ApiResponse<List<ParentChildDto>>>("/api/v1/parent/children", JsonOpts))!.Data!.First().StudentId;
        (await parent1.GetAsync($"/api/v1/mobile/home?childStudentId={unrelatedChild}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var aHome = (await admin.GetFromJsonAsync<ApiResponse<MobileHomeResponse>>("/api/v1/mobile/home", JsonOpts))!.Data!;
        aHome.ActiveRole.Should().Be("ADMIN");
        aHome.Admin.Should().NotBeNull();
        aHome.Admin!.PendingApprovals.PendingDiscounts.Should().BeGreaterThanOrEqualTo(1);

        var badge = (await admin.GetFromJsonAsync<ApiResponse<PendingApprovalsCountDto>>("/api/v1/dashboard/pending-approvals-count", JsonOpts))!.Data!;
        badge.Total.Should().Be(badge.PendingDiscounts + badge.PendingRefunds + badge.PendingExams + badge.PendingLeaves);
        badge.PendingDiscounts.Should().BeGreaterThanOrEqualTo(1);

        // Accountant is Web-only on mobile and cannot call Admin badge endpoint
        (await accountant.GetAsync("/api/v1/mobile/home")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await accountant.GetAsync("/api/v1/dashboard/pending-approvals-count")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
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
