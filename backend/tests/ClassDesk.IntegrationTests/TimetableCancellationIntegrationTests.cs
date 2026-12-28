using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Academics;
using ClassDesk.Application.Features.Attendance;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Notifications;
using ClassDesk.Application.Features.Teachers;
using ClassDesk.Application.Features.Timetable;
using ClassDesk.Domain.Enums;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

/// <summary>Admins cancelling (and restoring) one period on one date.</summary>
public sealed class TimetableCancellationIntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task Admin_Cancels_And_Restores_A_Period_And_Everyone_Sees_It()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var ctx = await LoadContextAsync(admin);
        var date = NextDate(DayOfWeek.Monday);
        var slot = ctx.Slots9A.Single(s => s.DayOfWeek == DayOfWeek.Monday && s.PeriodNumber == 1);
        const string reason = "Teacher attending the board exam meeting";

        // Only admins may cancel.
        var teacher = await AuthenticatedClientAsync(ctx.EmailOf(slot.TeacherId));
        (await teacher.PostAsJsonAsync("/api/v1/timetable/cancellations", new CancelPeriodRequest(slot.Id, date, reason)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // The date must be a day the period runs, today or later, and a reason is required.
        (await admin.PostAsJsonAsync("/api/v1/timetable/cancellations", new CancelPeriodRequest(slot.Id, date.AddDays(1), reason)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.PostAsJsonAsync("/api/v1/timetable/cancellations", new CancelPeriodRequest(slot.Id, date.AddDays(-14), reason)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.PostAsJsonAsync("/api/v1/timetable/cancellations", new CancelPeriodRequest(slot.Id, date, "   ")))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var res = await admin.PostAsJsonAsync("/api/v1/timetable/cancellations", new CancelPeriodRequest(slot.Id, date, $"  {reason} "));
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var cancelled = (await res.Content.ReadFromJsonAsync<ApiResponse<TimetableSubstitutionDto>>(JsonOpts))!.Data!;
        cancelled.Status.Should().Be(SubstitutionStatus.Cancelled);
        cancelled.SubstituteTeacherId.Should().BeNull();
        cancelled.Reason.Should().Be(reason);
        cancelled.ChangedByName.Should().NotBeNullOrWhiteSpace();

        (await admin.PostAsJsonAsync("/api/v1/timetable/cancellations", new CancelPeriodRequest(slot.Id, date, reason)))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Weekly views asked for from an earlier day show it on the right day.
        var week = await GetDataAsync<List<TimetableSlotDto>>(admin, $"/api/v1/timetable/section/{ctx.Section9A}?date={Iso(date.AddDays(-2))}");
        var shown = week.Single(s => s.Id == slot.Id);
        shown.IsCancelled.Should().BeTrue();
        shown.CancelReason.Should().Be(reason);
        shown.OccursOn.Should().Be(date);
        week.Where(s => s.Id != slot.Id && s.DayOfWeek == DayOfWeek.Monday).Should().OnlyContain(s => !s.IsCancelled);

        var student = await AuthenticatedClientAsync("student1@classdesk.school");
        (await GetDataAsync<List<TimetableSlotDto>>(student, $"/api/v1/timetable/my?date={Iso(date)}"))
            .Single(s => s.Id == slot.Id).IsCancelled.Should().BeTrue();
        (await GetDataAsync<List<TimetableSlotDto>>(student, "/api/v1/timetable/my"))
            .Single(s => s.Id == slot.Id).IsCancelled.Should().BeFalse("without a date there is no day to apply changes to");

        var parent = await AuthenticatedClientAsync("parent1@classdesk.school");
        var child9A = (await GetDataAsync<List<ParentChildDto>>(parent, "/api/v1/parent/children")).First(c => c.ClassRoomName == "Grade 9");
        (await GetDataAsync<List<TimetableSlotDto>>(parent, $"/api/v1/parent/children/{child9A.StudentId}/timetable?date={Iso(date)}"))
            .Single(s => s.Id == slot.Id).IsCancelled.Should().BeTrue();

        // The changes list has it; the older substitutions list (used by older apps) does not.
        (await GetDataAsync<List<TimetableSubstitutionDto>>(admin, $"/api/v1/timetable/changes?date={Iso(date)}"))
            .Should().ContainSingle(c => c.Id == cancelled.Id && c.Status == SubstitutionStatus.Cancelled);
        (await GetDataAsync<List<TimetableSubstitutionDto>>(admin, $"/api/v1/timetable/changes?from={Iso(Today)}"))
            .Should().Contain(c => c.Id == cancelled.Id);
        (await GetDataAsync<List<TimetableSubstitutionDto>>(admin, $"/api/v1/timetable/substitutions?date={Iso(date)}"))
            .Should().NotContain(c => c.Id == cancelled.Id);

        // Students, parents (once each) and the teacher were told, with the reason.
        (await NotificationsAsync(student)).Should().ContainSingle(n => n.Title == "Class cancelled" && n.Body.Contains(reason));
        (await NotificationsAsync(parent)).Should().ContainSingle(n => n.Title == "Class cancelled" && n.Body.Contains(reason) && n.Body.Contains("Grade 9"));
        (await NotificationsAsync(teacher)).Should().ContainSingle(n => n.Title == "Class cancelled" && n.Body.Contains(reason));

        // Period-wise attendance can't be taken for the cancelled class; daily attendance is unaffected.
        var periodUrl = $"/api/v1/attendance/session?sectionId={ctx.Section9A}&date={Iso(date)}&mode=PeriodWise&subjectId={slot.SubjectId}";
        var session = await GetDataAsync<AttendanceSessionDetailDto>(admin, periodUrl);
        session.IsCancelled.Should().BeTrue();
        session.CancelReason.Should().Be(reason);
        var save = await SavePeriodAttendanceAsync(admin, ctx, date, slot.SubjectId, session);
        save.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await save.Content.ReadAsStringAsync()).Should().Contain("PERIOD_CANCELLED");
        (await GetDataAsync<AttendanceSessionDetailDto>(admin, $"/api/v1/attendance/session?sectionId={ctx.Section9A}&date={Iso(date)}&mode=Daily"))
            .IsCancelled.Should().BeFalse();

        // Restoring is for admins only; afterwards the period and its attendance are back.
        (await teacher.DeleteAsync($"/api/v1/timetable/cancellations/{cancelled.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await admin.DeleteAsync($"/api/v1/timetable/cancellations/{cancelled.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.DeleteAsync($"/api/v1/timetable/cancellations/{cancelled.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await GetDataAsync<List<TimetableSlotDto>>(student, $"/api/v1/timetable/my?date={Iso(date)}"))
            .Single(s => s.Id == slot.Id).IsCancelled.Should().BeFalse();
        (await GetDataAsync<AttendanceSessionDetailDto>(admin, periodUrl)).IsCancelled.Should().BeFalse();
        (await NotificationsAsync(student)).Should().Contain(n => n.Title == "Class back on" && n.Body.Contains(DayMonth(date)));
        (await NotificationsAsync(teacher)).Should().Contain(n => n.Title == "Class back on" && n.Body.Contains(DayMonth(date)));
    }

    [Fact]
    public async Task Cancelling_A_Substituted_Period_Replaces_The_Substitute_And_A_New_Substitute_Puts_It_Back_On()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var ctx = await LoadContextAsync(admin);
        var date = NextDate(DayOfWeek.Tuesday);
        var slot = ctx.Slots9A.Single(s => s.DayOfWeek == DayOfWeek.Tuesday && s.PeriodNumber == 2);
        const string reason = "Class trip to the science centre";
        var freeUrl = $"/api/v1/timetable/free-teachers?academicYearId={ctx.YearId}&date={Iso(date)}&startTime={Clock(slot.StartTime)}&endTime={Clock(slot.EndTime)}";

        var free = await GetDataAsync<List<FreeTeacherDto>>(admin, freeUrl);
        free.Should().NotContain(t => t.Id == slot.TeacherId);
        var substitute = free.First(t => ctx.Teachers.Any(x => x.Id == t.Id && !string.IsNullOrEmpty(x.Email)));

        var subRes = await admin.PostAsJsonAsync("/api/v1/timetable/substitutions", new CreateSubstitutionRequest(slot.Id, date, substitute.Id, "On leave"));
        subRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var sub = (await subRes.Content.ReadFromJsonAsync<ApiResponse<TimetableSubstitutionDto>>(JsonOpts))!.Data!;

        var cancelRes = await admin.PostAsJsonAsync("/api/v1/timetable/cancellations", new CancelPeriodRequest(slot.Id, date, reason, NotifyStudentsAndParents: false));
        cancelRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var cancelled = (await cancelRes.Content.ReadFromJsonAsync<ApiResponse<TimetableSubstitutionDto>>(JsonOpts))!.Data!;
        cancelled.Id.Should().Be(sub.Id, "a period has one change per date, so the cancellation replaces the substitute");
        cancelled.SubstituteTeacherId.Should().BeNull();
        (await GetDataAsync<List<TimetableSubstitutionDto>>(admin, $"/api/v1/timetable/changes?date={Iso(date)}"))
            .Where(c => c.TimetableSlotId == slot.Id).Should().ContainSingle().Which.Status.Should().Be(SubstitutionStatus.Cancelled);

        // The substitute hears they are no longer needed; families were not messaged (notify was off).
        var substituteClient = await AuthenticatedClientAsync(ctx.EmailOf(substitute.Id));
        (await NotificationsAsync(substituteClient)).Should().Contain(n =>
            n.Title == "Substitution removed" && n.Body.Contains(DayMonth(date)) && n.Body.Contains("The class has been cancelled"));
        var student = await AuthenticatedClientAsync("student1@classdesk.school");
        (await NotificationsAsync(student)).Should().NotContain(n => n.Body.Contains(reason));

        // The cancelled period's own teacher is free at that time now.
        (await GetDataAsync<List<FreeTeacherDto>>(admin, freeUrl)).Should().Contain(t => t.Id == slot.TeacherId);

        // A cancellation can't be removed as if it were a substitution.
        (await admin.DeleteAsync($"/api/v1/timetable/substitutions/{cancelled.Id}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Assigning the same substitute again puts the class back on (the reused record must not clash on notification keys).
        var again = await admin.PostAsJsonAsync("/api/v1/timetable/substitutions", new CreateSubstitutionRequest(slot.Id, date, substitute.Id, "Trip moved"));
        again.StatusCode.Should().Be(HttpStatusCode.Created);
        var view = (await GetDataAsync<List<TimetableSlotDto>>(admin, $"/api/v1/timetable/section/{ctx.Section9A}?date={Iso(date)}")).Single(s => s.Id == slot.Id);
        view.IsCancelled.Should().BeFalse();
        view.IsSubstituted.Should().BeTrue();
        view.SubstituteTeacherId.Should().Be(substitute.Id);
        (await NotificationsAsync(student)).Should().Contain(n => n.Title == "Class back on" && n.Body.Contains(substitute.FullName));

        // A substitution isn't a cancellation, so it can't be "restored"; it is removed as a substitution.
        (await admin.DeleteAsync($"/api/v1/timetable/cancellations/{sub.Id}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await admin.DeleteAsync($"/api/v1/timetable/substitutions/{sub.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_Period_Cannot_Be_Cancelled_Once_Its_Attendance_Is_Taken()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var ctx = await LoadContextAsync(admin);
        var date = NextDate(DayOfWeek.Wednesday);
        var slot = ctx.Slots9A.Single(s => s.DayOfWeek == DayOfWeek.Wednesday && s.PeriodNumber == 3);

        var session = await GetDataAsync<AttendanceSessionDetailDto>(admin,
            $"/api/v1/attendance/session?sectionId={ctx.Section9A}&date={Iso(date)}&mode=PeriodWise&subjectId={slot.SubjectId}");
        (await SavePeriodAttendanceAsync(admin, ctx, date, slot.SubjectId, session)).StatusCode.Should().Be(HttpStatusCode.OK);

        var res = await admin.PostAsJsonAsync("/api/v1/timetable/cancellations", new CancelPeriodRequest(slot.Id, date, "Staff meeting"));
        res.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await res.Content.ReadAsStringAsync()).Should().Contain("PERIOD_ATTENDANCE_TAKEN");
    }

    [Fact]
    public async Task With_Two_Periods_Of_A_Subject_Attendance_Is_Blocked_Only_When_Both_Are_Cancelled()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var ctx = await LoadContextAsync(admin);
        var date = NextDate(DayOfWeek.Thursday);
        var first = ctx.Slots9A.Single(s => s.DayOfWeek == DayOfWeek.Thursday && s.PeriodNumber == 1);

        // A second Thursday period of the same subject, with the same teacher, after period 3.
        var create = await admin.PostAsJsonAsync("/api/v1/timetable/slots", new SaveTimetableSlotRequest(
            ctx.YearId, ctx.Section9A, first.SubjectId, first.TeacherId, DayOfWeek.Thursday, 4, new TimeOnly(11, 15), new TimeOnly(12, 0)));
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var second = (await create.Content.ReadFromJsonAsync<ApiResponse<TimetableSlotDto>>(JsonOpts))!.Data!;

        var url = $"/api/v1/attendance/session?sectionId={ctx.Section9A}&date={Iso(date)}&mode=PeriodWise&subjectId={first.SubjectId}";

        (await admin.PostAsJsonAsync("/api/v1/timetable/cancellations", new CancelPeriodRequest(first.Id, date, "Assembly", false)))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await GetDataAsync<AttendanceSessionDetailDto>(admin, url)).IsCancelled.Should().BeFalse("the subject's other period still runs");

        var secondRes = await admin.PostAsJsonAsync("/api/v1/timetable/cancellations", new CancelPeriodRequest(second.Id, date, "Assembly", false));
        secondRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var secondCancel = (await secondRes.Content.ReadFromJsonAsync<ApiResponse<TimetableSubstitutionDto>>(JsonOpts))!.Data!;
        var session = await GetDataAsync<AttendanceSessionDetailDto>(admin, url);
        session.IsCancelled.Should().BeTrue();
        (await SavePeriodAttendanceAsync(admin, ctx, date, first.SubjectId, session)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Put the second period back on and take attendance: now that period can't be cancelled again.
        (await admin.DeleteAsync($"/api/v1/timetable/cancellations/{secondCancel.Id}?notify=false")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SavePeriodAttendanceAsync(admin, ctx, date, first.SubjectId, session)).StatusCode.Should().Be(HttpStatusCode.OK);
        var blocked = await admin.PostAsJsonAsync("/api/v1/timetable/cancellations", new CancelPeriodRequest(second.Id, date, "Assembly", false));
        blocked.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await blocked.Content.ReadAsStringAsync()).Should().Contain("PERIOD_ATTENDANCE_TAKEN");
    }

    [Fact]
    public async Task Moving_A_Period_To_Another_Day_Clears_Its_Upcoming_Changes()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var ctx = await LoadContextAsync(admin);
        var template = ctx.Slots10A.First();

        var create = await admin.PostAsJsonAsync("/api/v1/timetable/slots", new SaveTimetableSlotRequest(
            ctx.YearId, ctx.Section10A, template.SubjectId, template.TeacherId, DayOfWeek.Saturday, 5, new TimeOnly(12, 0), new TimeOnly(12, 45)));
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var slot = (await create.Content.ReadFromJsonAsync<ApiResponse<TimetableSlotDto>>(JsonOpts))!.Data!;

        var cancelRes = await admin.PostAsJsonAsync("/api/v1/timetable/cancellations", new CancelPeriodRequest(slot.Id, NextDate(DayOfWeek.Saturday), "Exam duty", false));
        cancelRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var cancelled = (await cancelRes.Content.ReadFromJsonAsync<ApiResponse<TimetableSubstitutionDto>>(JsonOpts))!.Data!;

        var move = await admin.PutAsJsonAsync($"/api/v1/timetable/slots/{slot.Id}", new SaveTimetableSlotRequest(
            ctx.YearId, ctx.Section10A, template.SubjectId, template.TeacherId, DayOfWeek.Sunday, 5, new TimeOnly(12, 0), new TimeOnly(12, 45)));
        move.StatusCode.Should().Be(HttpStatusCode.OK);

        (await GetDataAsync<List<TimetableSubstitutionDto>>(admin, $"/api/v1/timetable/changes?from={Iso(Today)}"))
            .Should().NotContain(c => c.Id == cancelled.Id);
    }

    // ------------------------------------------------------------------ helpers

    private sealed record Context(
        Guid YearId,
        Guid Section9A,
        Guid Section10A,
        List<TimetableSlotDto> Slots9A,
        List<TimetableSlotDto> Slots10A,
        IReadOnlyList<TeacherListItemDto> Teachers)
    {
        public string EmailOf(Guid teacherId) => Teachers.Single(t => t.Id == teacherId).Email!;
    }

    private async Task<Context> LoadContextAsync(HttpClient admin)
    {
        var year = (await GetDataAsync<List<AcademicYearDto>>(admin, "/api/v1/academics/years")).Single(y => y.IsActive);
        var classes = await GetDataAsync<List<ClassRoomDto>>(admin, "/api/v1/academics/classes");
        var sec9A = classes.First(c => c.Name == "Grade 9").Sections.First().Id;
        var sec10A = classes.First(c => c.Name == "Grade 10").Sections.First().Id;
        var teachers = (await GetDataAsync<PagedResult<TeacherListItemDto>>(admin, "/api/v1/teachers?pageSize=50")).Items;
        return new Context(
            year.Id, sec9A, sec10A,
            await GetDataAsync<List<TimetableSlotDto>>(admin, $"/api/v1/timetable/section/{sec9A}"),
            await GetDataAsync<List<TimetableSlotDto>>(admin, $"/api/v1/timetable/section/{sec10A}"),
            teachers);
    }

    /// <summary>The next <paramref name="day"/> after today (never today, so tests don't depend on the time of day).</summary>
    private static DateOnly NextDate(DayOfWeek day) => PeriodCancellations.NextOccurrence(Today.AddDays(1), day);

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string DayMonth(DateOnly d) => d.ToString("d MMM", CultureInfo.InvariantCulture);
    private static string Clock(TimeOnly t) => t.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    private static Task<HttpResponseMessage> SavePeriodAttendanceAsync(HttpClient client, Context ctx, DateOnly date, Guid subjectId, AttendanceSessionDetailDto session) =>
        client.PostAsJsonAsync("/api/v1/attendance/sessions", new SaveAttendanceSessionRequest(
            ctx.YearId, ctx.Section9A, AttendanceMode.PeriodWise, date, subjectId, null,
            session.Students.Select(s => new MarkAttendanceItem(s.StudentId, AttendanceStatus.Present)).ToList()));

    private static Task<List<NotificationLogItemDto>> NotificationsAsync(HttpClient client) =>
        GetDataAsync<List<NotificationLogItemDto>>(client, "/api/v1/notifications/my?limit=100");

    private static async Task<T> GetDataAsync<T>(HttpClient client, string url)
    {
        var res = await client.GetAsync(url);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<ApiResponse<T>>(JsonOpts))!.Data!;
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
