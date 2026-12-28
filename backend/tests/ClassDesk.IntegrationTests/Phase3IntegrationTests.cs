using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Academics;
using ClassDesk.Application.Features.Attendance;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Students;
using ClassDesk.Application.Features.Teachers;
using ClassDesk.Application.Features.Timetable;
using ClassDesk.Domain.Enums;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

public sealed class Phase3IntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Timetable_ClashDetection_And_Substitution_Work()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var years = (await admin.GetFromJsonAsync<ApiResponse<List<AcademicYearDto>>>("/api/v1/academics/years", JsonOpts))!.Data!;
        var year = years.Single(y => y.IsActive);
        var classes = (await admin.GetFromJsonAsync<ApiResponse<List<ClassRoomDto>>>("/api/v1/academics/classes", JsonOpts))!.Data!;
        var sec9A = classes.First(c => c.Name == "Grade 9").Sections.First();
        var sec10A = classes.First(c => c.Name == "Grade 10").Sections.First();
        var subjects = (await admin.GetFromJsonAsync<ApiResponse<List<SubjectDto>>>("/api/v1/academics/subjects", JsonOpts))!.Data!;
        var teachers = (await admin.GetFromJsonAsync<ApiResponse<PagedResult<TeacherListItemDto>>>("/api/v1/teachers", JsonOpts))!.Data!.Items;
        var math = subjects.First(s => s.Code == "MATH");
        var teacher1 = teachers.First(t => t.Email == "teacher1@classdesk.school");

        // Saturday slot 1 for Grade 9A with teacher1 in Room 305
        var createOk = await admin.PostAsJsonAsync("/api/v1/timetable/slots", new SaveTimetableSlotRequest(
            year.Id, sec9A.Id, math.Id, teacher1.Id, DayOfWeek.Saturday, 1, new TimeOnly(8, 30), new TimeOnly(9, 15), "305"));
        createOk.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdSlot = (await createOk.Content.ReadFromJsonAsync<ApiResponse<TimetableSlotDto>>(JsonOpts))!.Data!;

        // Teacher clash: same teacher in Grade 10A at overlapping time on Saturday
        var teacherClash = await admin.PostAsJsonAsync("/api/v1/timetable/slots", new SaveTimetableSlotRequest(
            year.Id, sec10A.Id, math.Id, teacher1.Id, DayOfWeek.Saturday, 1, new TimeOnly(8, 45), new TimeOnly(9, 30), "306"));
        teacherClash.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Room clash: different teacher in Room 305 at same time
        var teacher2 = teachers.First(t => t.Email == "teacher2@classdesk.school");
        var roomClash = await admin.PostAsJsonAsync("/api/v1/timetable/slots", new SaveTimetableSlotRequest(
            year.Id, sec10A.Id, math.Id, teacher2.Id, DayOfWeek.Saturday, 1, new TimeOnly(8, 30), new TimeOnly(9, 15), "305"));
        roomClash.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Next Saturday date for substitution
        var sat = DateOnly.FromDateTime(DateTime.UtcNow);
        while (sat.DayOfWeek != DayOfWeek.Saturday) sat = sat.AddDays(1);

        var free = (await admin.GetFromJsonAsync<ApiResponse<List<FreeTeacherDto>>>(
            $"/api/v1/timetable/free-teachers?academicYearId={year.Id}&date={sat:yyyy-MM-dd}&startTime=08:30:00&endTime=09:15:00", JsonOpts))!.Data!;
        free.Should().NotContain(t => t.Id == teacher1.Id);
        free.Should().Contain(t => t.Id == teacher2.Id);

        // Assign substitute teacher2
        var subRes = await admin.PostAsJsonAsync("/api/v1/timetable/substitutions",
            new CreateSubstitutionRequest(createdSlot.Id, sat, teacher2.Id, "Medical leave"));
        subRes.StatusCode.Should().Be(HttpStatusCode.Created);

        // Verify student sees their timetable
        var student = await AuthenticatedClientAsync("student1@classdesk.school");
        var mySlots = (await student.GetFromJsonAsync<ApiResponse<List<TimetableSlotDto>>>("/api/v1/timetable/my", JsonOpts))!.Data!;
        mySlots.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Attendance_Save_QrCheckIn_And_LowAttendance_Work()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var years = (await admin.GetFromJsonAsync<ApiResponse<List<AcademicYearDto>>>("/api/v1/academics/years", JsonOpts))!.Data!;
        var year = years.Single(y => y.IsActive);
        var classes = (await admin.GetFromJsonAsync<ApiResponse<List<ClassRoomDto>>>("/api/v1/academics/classes", JsonOpts))!.Data!;
        var sec9A = classes.First(c => c.Name == "Grade 9").Sections.First();

        // Low attendance alerts already catch seeded absent students (student3 & student18)
        var lows = (await admin.GetFromJsonAsync<ApiResponse<List<LowAttendanceStudentDto>>>(
            $"/api/v1/attendance/low-attendance?academicYearId={year.Id}&thresholdPercent=75", JsonOpts))!.Data!;
        lows.Should().NotBeEmpty();

        // Teacher1 marks today's Daily attendance for Grade 9A
        var teacher = await AuthenticatedClientAsync("teacher1@classdesk.school");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var loaded = (await teacher.GetFromJsonAsync<ApiResponse<AttendanceSessionDetailDto>>(
            $"/api/v1/attendance/session?sectionId={sec9A.Id}&date={today:yyyy-MM-dd}&mode=Daily", JsonOpts))!.Data!;
        loaded.Students.Should().HaveCountGreaterThanOrEqualTo(15);

        var saveRes = await teacher.PostAsJsonAsync("/api/v1/attendance/sessions", new SaveAttendanceSessionRequest(
            year.Id, sec9A.Id, AttendanceMode.Daily, today, null, null,
            loaded.Students.Select(s => new MarkAttendanceItem(s.StudentId, AttendanceStatus.Absent, "Testing QR")).ToList()));
        saveRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var saved = (await saveRes.Content.ReadFromJsonAsync<ApiResponse<AttendanceSessionDetailDto>>(JsonOpts))!.Data!;
        saved.SessionId.Should().NotBeNull();

        // Generate 60s QR token
        var qrRes = await teacher.PostAsync($"/api/v1/attendance/sessions/{saved.SessionId}/qr", null);
        qrRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var qr = (await qrRes.Content.ReadFromJsonAsync<ApiResponse<QrCodeResponse>>(JsonOpts))!.Data!;
        qr.ValidSeconds.Should().Be(60);

        // Student1 (in Grade 9A) scans QR -> marked Present
        var student1 = await AuthenticatedClientAsync("student1@classdesk.school");
        var checkIn = await student1.PostAsJsonAsync("/api/v1/attendance/qr/check-in", new QrCheckInRequest(qr.SessionId, qr.QrToken));
        checkIn.StatusCode.Should().Be(HttpStatusCode.OK);

        // Wrong token rejected
        var badQr = await student1.PostAsJsonAsync("/api/v1/attendance/qr/check-in", new QrCheckInRequest(qr.SessionId, "invalid-token"));
        badQr.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Student16 (Grade 10A) blocked from Grade 9A QR session
        var student16 = await AuthenticatedClientAsync("student16@classdesk.school");
        var wrongSection = await student16.PostAsJsonAsync("/api/v1/attendance/qr/check-in", new QrCheckInRequest(qr.SessionId, qr.QrToken));
        wrongSection.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Student1 summary works
        var summary = (await student1.GetFromJsonAsync<ApiResponse<StudentAttendanceSummaryDto>>("/api/v1/attendance/my-summary", JsonOpts))!.Data!;
        summary.TotalCount.Should().BeGreaterThan(0);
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
