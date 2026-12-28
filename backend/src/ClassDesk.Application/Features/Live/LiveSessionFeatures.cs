using System.Globalization;
using System.Text.Json;
using ClassDesk.Application.Common.Helpers;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Features.Modules;
using ClassDesk.Application.Features.Timetable;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Live;
using ClassDesk.Domain.Entities.Operations;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Live;

/// <summary>A parent–teacher meeting or an online class, as one person sees it.</summary>
/// <param name="Title">What the host typed; empty when they left it blank (the apps then show e.g. "Maths online class").</param>
/// <param name="IsMissed">Booked, but the booked time passed without it starting.</param>
/// <param name="CanStart">The caller may start (or reopen) it now.</param>
/// <param name="CanJoin">It is running, so invited people can join.</param>
/// <param name="CanManage">The caller runs it (host, its teacher or an admin): may end or cancel it and see who joined.</param>
/// <param name="JoinedCount">Students (online class) or parents (meeting) who joined.</param>
public sealed record LiveSessionDto(
    Guid Id,
    LiveSessionKind Kind,
    LiveSessionStatus Status,
    string Title,
    string? Agenda,
    DateTime ScheduledStartUtc,
    DateTime ScheduledEndUtc,
    int DurationMinutes,
    DateTime? StartedAtUtc,
    DateTime? EndedAtUtc,
    string HostName,
    string? TeacherName,
    Guid? StudentId,
    string? StudentName,
    Guid? SectionId,
    string? ClassRoomName,
    string? SectionName,
    Guid? SubjectId,
    string? SubjectName,
    Guid? TimetableSlotId,
    bool AutoAttendance,
    bool AttendanceFilled,
    string? CancelReason,
    bool IsMissed,
    bool CanStart,
    bool CanJoin,
    bool CanManage,
    int JoinedCount);

/// <summary>One invited person (or someone else who joined) in the after-call report.</summary>
public sealed record LiveAttendeeDto(
    Guid? UserId,
    Guid? StudentId,
    string Name,
    string RoleCode,
    string? RollNumber,
    bool Joined,
    DateTime? FirstJoinedAtUtc,
    DateTime? LastLeftAtUtc,
    int MinutesAttended,
    bool IsOnline,
    bool Removed,
    AttendanceStatus? Attendance);

/// <param name="TimesAreExact">The video service reported joins and leaves, so times and minutes are exact.</param>
public sealed record LiveSessionReportDto(LiveSessionDto Session, bool TimesAreExact, IReadOnlyList<LiveAttendeeDto> Attendees);

/// <summary>Everything the website or app needs to connect to the call.</summary>
public sealed record LiveJoinDto(
    Guid SessionId,
    LiveSessionKind Kind,
    string Title,
    string ServerUrl,
    string Token,
    string Identity,
    string DisplayName,
    bool CanModerate,
    DateTime ScheduledEndUtc);

public sealed record MeetingStudentDto(
    Guid StudentId, string FullName, string AdmissionNumber, string ClassRoomName, string SectionName, string RollNumber, int ParentCount);

public sealed record LiveClassTargetDto(
    Guid SectionId, string ClassRoomName, string SectionName, Guid SubjectId, string SubjectName, int StudentCount);

public sealed record LivePeriodDto(
    Guid TimetableSlotId,
    Guid SectionId,
    string ClassRoomName,
    string SectionName,
    Guid SubjectId,
    string SubjectName,
    int PeriodNumber,
    TimeOnly StartTime,
    TimeOnly EndTime,
    bool IsCancelled,
    Guid? LiveSessionId,
    LiveSessionStatus? LiveSessionStatus);

/// <param name="Targets">Class sections and subjects the caller may hold online classes for.</param>
/// <param name="TodayPeriods">The caller's timetable periods today (empty when the timetable is turned off).</param>
/// <param name="AttendanceOn">Attendance is on, so classes can fill it in automatically.</param>
public sealed record LiveClassOptionsDto(IReadOnlyList<LiveClassTargetDto> Targets, IReadOnlyList<LivePeriodDto> TodayPeriods, bool AttendanceOn);

public sealed record VideoStatusDto(bool Configured);

public sealed record ScheduleMeetingRequest(Guid StudentId, DateTime StartsAtUtc, int DurationMinutes, string? Title = null, string? Agenda = null);

/// <summary>
/// Book an online class: for a timetable period (<paramref name="TimetableSlotId"/>), or for a section and subject.
/// Without <paramref name="StartsAtUtc"/> it is booked for now (the teacher then starts it straight away).
/// </summary>
public sealed record ScheduleOnlineClassRequest(
    Guid? TimetableSlotId = null,
    Guid? SectionId = null,
    Guid? SubjectId = null,
    DateTime? StartsAtUtc = null,
    int? DurationMinutes = null,
    string? Title = null,
    string? Agenda = null,
    bool AutoAttendance = true);

public sealed record CancelLiveSessionRequest(string? Reason = null);

/// <summary>Turn off one person's microphone, or everyone's but the caller's when <paramref name="UserId"/> is empty.</summary>
public sealed record MuteLiveParticipantsRequest(Guid? UserId = null);

public static class LiveSessionRules
{
    public const int MinMinutes = 10;
    public const int MaxMinutes = 180;
    public const int DefaultClassMinutes = 45;
    /// <summary>The host may start this many minutes before the booked time.</summary>
    public const int EarlyStartMinutes = 15;
    /// <summary>Calls still running this long after the booked end are closed (so a forgotten call doesn't keep costing).</summary>
    public const int OvertimeMinutes = 30;
    /// <summary>Online class: joining later than this after the class started counts as late.</summary>
    public const int LateAfterMinutes = 10;
    /// <summary>Invited people get a reminder this long before the start.</summary>
    public const int ReminderMinutes = 10;
    public const int MaxDaysAhead = 120;
    public const int MeetingMaxParticipants = 10;
    public const int RoomEmptyTimeoutSeconds = 600;
    public const int RoomDepartureTimeoutSeconds = 120;
    public static readonly TimeSpan JoinPassValidFor = TimeSpan.FromHours(2);
}

public sealed class ScheduleMeetingValidator : AbstractValidator<ScheduleMeetingRequest>
{
    public ScheduleMeetingValidator()
    {
        RuleFor(x => x.StudentId).NotEmpty().WithMessage("Choose the student this meeting is about.");
        RuleFor(x => x.StartsAtUtc).NotEmpty().WithMessage("Choose the date and time of the meeting.");
        RuleFor(x => x.DurationMinutes).InclusiveBetween(LiveSessionRules.MinMinutes, LiveSessionRules.MaxMinutes)
            .WithMessage($"A meeting can last from {LiveSessionRules.MinMinutes} to {LiveSessionRules.MaxMinutes} minutes.");
        RuleFor(x => x.Title).MaximumLength(160).WithMessage("Keep the title under 160 characters.");
        RuleFor(x => x.Agenda).MaximumLength(1000).WithMessage("Keep the notes under 1000 characters.");
    }
}

public sealed class CancelLiveSessionValidator : AbstractValidator<CancelLiveSessionRequest>
{
    public CancelLiveSessionValidator()
    {
        RuleFor(x => x.Reason).MaximumLength(300).WithMessage("Keep the reason under 300 characters.");
    }
}

public sealed class ScheduleOnlineClassValidator : AbstractValidator<ScheduleOnlineClassRequest>
{
    public ScheduleOnlineClassValidator()
    {
        RuleFor(x => x).Must(x => x.TimetableSlotId.HasValue || (x.SectionId.HasValue && x.SubjectId.HasValue))
            .WithName("Class").WithMessage("Choose the class and subject.");
        RuleFor(x => x.DurationMinutes!.Value).InclusiveBetween(LiveSessionRules.MinMinutes, LiveSessionRules.MaxMinutes)
            .When(x => x.DurationMinutes.HasValue)
            .WithName("DurationMinutes")
            .WithMessage($"A class can last from {LiveSessionRules.MinMinutes} to {LiveSessionRules.MaxMinutes} minutes.");
        RuleFor(x => x.Title).MaximumLength(160).WithMessage("Keep the title under 160 characters.");
        RuleFor(x => x.Agenda).MaximumLength(1000).WithMessage("Keep the notes under 1000 characters.");
    }
}

public interface ILiveSessionService
{
    VideoStatusDto GetVideoStatus();
    Task<IReadOnlyList<LiveSessionDto>> ListAsync(LiveSessionKind kind, string? scope, CancellationToken ct = default);
    Task<LiveSessionDto> GetAsync(LiveSessionKind kind, Guid id, CancellationToken ct = default);
    Task<LiveSessionDto> ScheduleMeetingAsync(ScheduleMeetingRequest request, CancellationToken ct = default);
    Task<LiveSessionDto> ScheduleOnlineClassAsync(ScheduleOnlineClassRequest request, CancellationToken ct = default);
    Task<LiveJoinDto> JoinAsync(LiveSessionKind kind, Guid id, CancellationToken ct = default);
    Task<LiveSessionDto> EndAsync(LiveSessionKind kind, Guid id, CancellationToken ct = default);
    Task<LiveSessionDto> CancelAsync(LiveSessionKind kind, Guid id, CancelLiveSessionRequest request, CancellationToken ct = default);
    Task<LiveSessionReportDto> GetReportAsync(LiveSessionKind kind, Guid id, CancellationToken ct = default);
    Task<int> MuteAsync(LiveSessionKind kind, Guid id, MuteLiveParticipantsRequest request, CancellationToken ct = default);
    Task RemoveParticipantAsync(LiveSessionKind kind, Guid id, Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<MeetingStudentDto>> ListMeetingStudentsAsync(string? search, CancellationToken ct = default);
    Task<LiveClassOptionsDto> GetClassOptionsAsync(CancellationToken ct = default);

    /// <summary>A report from the video service (webhook). Returns false when it isn't about a ClassDesk call.</summary>
    Task<bool> HandleVideoEventAsync(VideoEvent videoEvent, CancellationToken ct = default);

    /// <summary>Closes calls running far past their booked end and sends start reminders. Returns calls closed.</summary>
    Task<int> RunHousekeepingAsync(CancellationToken ct = default);
}

public sealed class LiveSessionService(
    IAppDbContext db,
    ICurrentUser currentUser,
    ICurrentTenant currentTenant,
    IDateTimeProvider clock,
    IVideoProvider video,
    IInstituteModuleService modules,
    ITimetableService timetable,
    INotificationSender notifications) : ILiveSessionService
{
    private const string RoleHost = "HOST";
    private const string RoleTeacher = "TEACHER";
    private const string RoleAdmin = "ADMIN";
    private const string RoleStudent = "STUDENT";
    private const string RoleParent = "PARENT";

    private static readonly TimeZoneInfo India = FindIndiaTimeZone();

    private enum Seat { None, Host, Teacher, Admin, Student, Parent }

    private sealed record Caller(Guid UserId, string Name, bool IsAdmin, Guid? TeacherId, Guid? StudentId, Guid? ParentId);

    private sealed record Row(
        LiveSession S, string? TeacherName, string? StudentName, string? ClassRoomName, string? SectionName, string? SubjectName, int JoinedCount);

    public VideoStatusDto GetVideoStatus() => new(video.IsConfigured);

    // ───────────────────────── Lists and details ─────────────────────────

    public async Task<IReadOnlyList<LiveSessionDto>> ListAsync(LiveSessionKind kind, string? scope, CancellationToken ct = default)
    {
        var caller = await GetCallerAsync(ct);
        var now = clock.UtcNow;
        var q = db.LiveSessions.AsNoTracking().Where(s => s.Kind == kind);

        if (!caller.IsAdmin)
        {
            var uid = caller.UserId;
            var tid = caller.TeacherId;
            var mine = await StudentSectionAsync(caller, ct);
            Guid? sectionId = mine?.SectionId;
            Guid? yearId = mine?.YearId;
            var children = caller.ParentId is Guid pid
                ? await db.ParentStudents.Where(ps => ps.ParentId == pid).Select(ps => ps.StudentId).ToListAsync(ct)
                : [];

            q = kind == LiveSessionKind.OnlineClass
                ? q.Where(s => s.HostUserId == uid || (tid != null && s.TeacherId == tid) ||
                               (sectionId != null && s.SectionId == sectionId && s.AcademicYearId == yearId))
                : q.Where(s => s.HostUserId == uid || (tid != null && s.TeacherId == tid) ||
                               (s.StudentId != null && children.Contains(s.StudentId.Value)));
        }

        List<Row> rows;
        if (string.Equals(scope, "past", StringComparison.OrdinalIgnoreCase))
        {
            rows = await Project(q
                    .Where(s => s.Status == LiveSessionStatus.Ended || s.Status == LiveSessionStatus.Cancelled ||
                                (s.Status == LiveSessionStatus.Scheduled && s.ScheduledStartUtc < now))
                    .OrderByDescending(s => s.ScheduledStartUtc)
                    .Take(100))
                .ToListAsync(ct);
            rows = rows.Where(r => !IsUpcoming(r.S, now, IsModerator(r.S, caller))).ToList();
        }
        else
        {
            // Nothing booked to start before this can still be running, unless it is live.
            var earliest = now.AddMinutes(-LiveSessionRules.MaxMinutes);
            rows = await Project(q
                    .Where(s => s.Status == LiveSessionStatus.Live ||
                                ((s.Status == LiveSessionStatus.Scheduled || (s.Status == LiveSessionStatus.Ended && !s.ClosedByHost)) &&
                                 s.ScheduledStartUtc >= earliest))
                    .OrderBy(s => s.ScheduledStartUtc)
                    .Take(200))
                .ToListAsync(ct);
            rows = rows.Where(r => IsUpcoming(r.S, now, IsModerator(r.S, caller))).ToList();
        }

        return rows.Select(r => Map(r, caller, now)).ToList();
    }

    public async Task<LiveSessionDto> GetAsync(LiveSessionKind kind, Guid id, CancellationToken ct = default)
    {
        var caller = await GetCallerAsync(ct);
        var session = await FindAsync(kind, id, tracking: false, ct);
        if (await SeatOfAsync(session, caller, ct) == Seat.None) throw NotInvited(kind);
        return await DtoAsync(id, caller, ct);
    }

    // ───────────────────────── Booking ─────────────────────────

    public async Task<LiveSessionDto> ScheduleMeetingAsync(ScheduleMeetingRequest request, CancellationToken ct = default)
    {
        var caller = await GetCallerAsync(ct);
        if (!caller.IsAdmin && caller.TeacherId is null)
            throw new DomainException("FORBIDDEN", "Only teachers and admins can book parent meetings.", 403);

        var start = CheckStart(request.StartsAtUtc);
        var yearId = await ActiveYearIdAsync(ct);
        var student = await db.Students.AsNoTracking()
            .Where(s => s.Id == request.StudentId && s.IsActive)
            .Select(s => new
            {
                s.Id,
                s.FullName,
                SectionId = s.Enrollments
                    .Where(e => e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active)
                    .Select(e => (Guid?)e.SectionId)
                    .FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student not found.", 404);

        if (!caller.IsAdmin)
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
            if (student.SectionId is not Guid sectionId || !scope.CanAccessSection(sectionId))
                throw new DomainException("STUDENT_ACCESS_DENIED", "You can only book meetings about students in your classes.", 403);
        }

        var parentUserIds = await ParentUserIdsAsync(student.Id, ct);
        if (parentUserIds.Count == 0)
            throw new DomainException("NO_PARENT_ACCOUNT", "This student has no parent account yet, so there is nobody to invite. Add a parent first.", 409);

        var session = new LiveSession
        {
            Kind = LiveSessionKind.ParentMeeting,
            Title = request.Title?.Trim() ?? string.Empty,
            Agenda = NullIfBlank(request.Agenda),
            ScheduledStartUtc = start,
            DurationMinutes = request.DurationMinutes,
            HostUserId = caller.UserId,
            HostName = caller.Name,
            TeacherId = caller.TeacherId,
            StudentId = student.Id,
            AcademicYearId = yearId,
            CreatedByUserId = caller.UserId
        };
        session.RoomName = RoomNameFor(session);
        db.LiveSessions.Add(session);
        Audit("LIVE_SESSION_SCHEDULED", session, null, new { session.Kind, session.StudentId, session.ScheduledStartUtc, session.DurationMinutes });

        await NotifyAsync(parentUserIds, "Parent–teacher meeting booked",
            $"{caller.Name} booked a video meeting about {student.FullName} on {When(start)}. You can join it in ClassDesk at that time.",
            $"live:{session.Id:N}:booked:", ct);

        await db.SaveChangesAsync(ct);
        return await DtoAsync(session.Id, caller, ct);
    }

    public async Task<LiveSessionDto> ScheduleOnlineClassAsync(ScheduleOnlineClassRequest request, CancellationToken ct = default)
    {
        var caller = await GetCallerAsync(ct);
        if (!caller.IsAdmin && caller.TeacherId is null)
            throw new DomainException("FORBIDDEN", "Only teachers and admins can hold online classes.", 403);

        var now = clock.UtcNow;
        var yearId = await ActiveYearIdAsync(ct);
        Guid sectionId, subjectId;
        Guid? slotId = null;
        var teacherId = caller.TeacherId;
        var duration = request.DurationMinutes ?? LiveSessionRules.DefaultClassMinutes;

        if (request.TimetableSlotId is Guid requestedSlot)
        {
            var slot = await db.TimetableSlots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == requestedSlot, ct)
                ?? throw new DomainException("TIMETABLE_SLOT_NOT_FOUND", "That timetable period was not found.", 404);
            var today = DateOnly.FromDateTime(now);

            if (!caller.IsAdmin)
            {
                var substituting = await db.TimetableSubstitutions.AnyAsync(x =>
                    x.TimetableSlotId == slot.Id && x.SubstitutionDate == today &&
                    x.SubstituteTeacherId == caller.TeacherId && x.Status == SubstitutionStatus.Assigned, ct);
                if (slot.TeacherId != caller.TeacherId && !substituting)
                    throw new DomainException("SLOT_ACCESS_DENIED", "You can only hold online classes for your own periods.", 403);
            }
            else if (teacherId is null)
            {
                teacherId = slot.TeacherId;
            }

            var (isCancelled, _) = await PeriodCancellations.GetAttendanceBlockAsync(db, slot.AcademicYearId, slot.SectionId, slot.SubjectId, slot.Id, today, ct);
            if (isCancelled)
                throw new DomainException("PERIOD_CANCELLED", "This period is cancelled for today.", 409);

            sectionId = slot.SectionId;
            subjectId = slot.SubjectId;
            slotId = slot.Id;
            yearId = slot.AcademicYearId;
            if (request.DurationMinutes is null)
            {
                var minutes = (int)(slot.EndTime - slot.StartTime).TotalMinutes;
                duration = Math.Clamp(minutes, LiveSessionRules.MinMinutes, LiveSessionRules.MaxMinutes);
            }

            var dayStart = now.Date;
            var dayEnd = dayStart.AddDays(1);
            var existing = await db.LiveSessions.AsNoTracking()
                .Where(s => s.TimetableSlotId == slot.Id && s.ScheduledStartUtc >= dayStart && s.ScheduledStartUtc < dayEnd &&
                            (s.Status == LiveSessionStatus.Scheduled || s.Status == LiveSessionStatus.Live))
                .Select(s => (Guid?)s.Id)
                .FirstOrDefaultAsync(ct);
            if (existing is not null)
                throw new DomainException("LIVE_ALREADY_EXISTS", "An online class for this period is already booked for today.", 409);
        }
        else
        {
            sectionId = request.SectionId!.Value;
            subjectId = request.SubjectId!.Value;
            if (!caller.IsAdmin)
            {
                var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
                if (!scope.CanTeachSubjectInSection(sectionId, subjectId))
                    throw new DomainException("SECTION_ACCESS_DENIED", "You can only hold online classes for the classes and subjects you teach.", 403);
            }
            if (!await db.Sections.AnyAsync(s => s.Id == sectionId, ct))
                throw new DomainException("SECTION_NOT_FOUND", "Section not found.", 404);
            if (!await db.Subjects.AnyAsync(s => s.Id == subjectId, ct))
                throw new DomainException("SUBJECT_NOT_FOUND", "Subject not found.", 404);
        }

        var start = request.StartsAtUtc is DateTime at ? CheckStart(at) : now;
        var session = new LiveSession
        {
            Kind = LiveSessionKind.OnlineClass,
            Title = request.Title?.Trim() ?? string.Empty,
            Agenda = NullIfBlank(request.Agenda),
            ScheduledStartUtc = start,
            DurationMinutes = duration,
            HostUserId = caller.UserId,
            HostName = caller.Name,
            TeacherId = teacherId,
            AcademicYearId = yearId,
            SectionId = sectionId,
            SubjectId = subjectId,
            TimetableSlotId = slotId,
            AutoAttendance = request.AutoAttendance,
            CreatedByUserId = caller.UserId
        };
        session.RoomName = RoomNameFor(session);
        db.LiveSessions.Add(session);
        Audit("LIVE_SESSION_SCHEDULED", session, null, new { session.Kind, session.SectionId, session.SubjectId, session.ScheduledStartUtc, session.DurationMinutes });

        // A class starting now is announced when the teacher starts it.
        if (start > now.AddMinutes(5))
        {
            var subjectName = await db.Subjects.Where(s => s.Id == subjectId).Select(s => s.Name).FirstOrDefaultAsync(ct) ?? "Online class";
            await NotifyAsync(await StudentUserIdsAsync(sectionId, yearId, ct), "Online class booked",
                $"{subjectName} online class with {caller.Name} on {When(start)}. Join it in ClassDesk at that time.",
                $"live:{session.Id:N}:booked:", ct);
        }

        await db.SaveChangesAsync(ct);
        return await DtoAsync(session.Id, caller, ct);
    }

    // ───────────────────────── Joining, ending, cancelling ─────────────────────────

    public async Task<LiveJoinDto> JoinAsync(LiveSessionKind kind, Guid id, CancellationToken ct = default)
    {
        var caller = await GetCallerAsync(ct);
        var session = await FindAsync(kind, id, tracking: true, ct);
        var seat = await SeatOfAsync(session, caller, ct);
        if (seat == Seat.None) throw NotInvited(kind);
        if (!video.IsConfigured)
            throw new DomainException("VIDEO_NOT_CONFIGURED", "Video calls are not set up yet. Please ask ClassDesk support to set them up.", 503);

        var now = clock.UtcNow;
        var moderator = Moderates(seat);
        var noun = Noun(kind);
        switch (session.Status)
        {
            case LiveSessionStatus.Cancelled:
                throw new DomainException("LIVE_CANCELLED", $"This {noun} was cancelled.", 409);
            case LiveSessionStatus.Ended when !(moderator && CanStartAt(session, now)):
                throw new DomainException("LIVE_ENDED", $"This {noun} has ended.", 409);
            case LiveSessionStatus.Scheduled when !moderator:
                throw new DomainException("LIVE_NOT_STARTED", $"The {noun} hasn't started yet. The Join button turns on when the teacher starts it.", 409);
            case LiveSessionStatus.Scheduled when now < session.ScheduledStartUtc.AddMinutes(-LiveSessionRules.EarlyStartMinutes):
                throw new DomainException("LIVE_TOO_EARLY", $"It's too early to start. You can start {LiveSessionRules.EarlyStartMinutes} minutes before the start time.", 409);
            case LiveSessionStatus.Scheduled when now >= EndOf(session):
                throw new DomainException("LIVE_TIME_PASSED", $"The time for this {noun} has passed. Book a new one.", 409);
        }

        var participant = await db.LiveSessionParticipants.FirstOrDefaultAsync(p => p.LiveSessionId == session.Id && p.UserId == caller.UserId, ct);
        if (participant?.RemovedAtUtc is not null)
            throw new DomainException("LIVE_REMOVED", $"The host removed you from this {noun}.", 403);

        if (session.Status != LiveSessionStatus.Live)
            await StartAsync(session, ct);

        var role = seat switch
        {
            Seat.Host => RoleHost,
            Seat.Teacher => RoleTeacher,
            Seat.Admin => RoleAdmin,
            Seat.Student => RoleStudent,
            _ => RoleParent
        };
        if (participant is null)
        {
            participant = new LiveSessionParticipant { LiveSessionId = session.Id, UserId = caller.UserId };
            db.LiveSessionParticipants.Add(participant);
        }
        participant.DisplayName = caller.Name;
        participant.RoleCode = role;
        participant.StudentId = seat == Seat.Student ? caller.StudentId : null;
        participant.JoinRequestedAtUtc = now;
        await db.SaveChangesAsync(ct);

        // Students may talk and show their camera; sharing the screen is for the teacher (and both sides of a meeting).
        var grant = seat == Seat.Student
            ? new VideoJoinGrant(Camera: true, Microphone: true, ScreenShare: false, Chat: true)
            : new VideoJoinGrant(Camera: true, Microphone: true, ScreenShare: true, Chat: true);
        var identity = caller.UserId.ToString("N");
        var metadata = JsonSerializer.Serialize(new { role, moderator });
        var token = video.CreateJoinToken(session.RoomName, identity, caller.Name, metadata, grant, LiveSessionRules.JoinPassValidFor);

        return new LiveJoinDto(session.Id, session.Kind, session.Title, video.ServerUrl, token, identity, caller.Name, moderator, EndOf(session));
    }

    public async Task<LiveSessionDto> EndAsync(LiveSessionKind kind, Guid id, CancellationToken ct = default)
    {
        var caller = await GetCallerAsync(ct);
        var session = await FindAsync(kind, id, tracking: true, ct);
        if (!Moderates(await SeatOfAsync(session, caller, ct)))
            throw new DomainException("FORBIDDEN", $"Only the host can end this {Noun(kind)}.", 403);

        switch (session.Status)
        {
            case LiveSessionStatus.Live:
                await FinalizeAsync(session, closedByHost: true, ct);
                await TryCloseRoomAsync(session.RoomName, ct);
                break;
            case LiveSessionStatus.Ended when !session.ClosedByHost:
                // It closed by itself when everyone left; ending it means it can't be reopened.
                session.ClosedByHost = true;
                await db.SaveChangesAsync(ct);
                break;
            case LiveSessionStatus.Scheduled:
                throw new DomainException("LIVE_NOT_STARTED", $"This {Noun(kind)} hasn't started. Cancel it instead.", 409);
        }

        return await DtoAsync(session.Id, caller, ct);
    }

    public async Task<LiveSessionDto> CancelAsync(LiveSessionKind kind, Guid id, CancelLiveSessionRequest request, CancellationToken ct = default)
    {
        var caller = await GetCallerAsync(ct);
        var session = await FindAsync(kind, id, tracking: true, ct);
        if (!Moderates(await SeatOfAsync(session, caller, ct)))
            throw new DomainException("FORBIDDEN", $"Only the host can cancel this {Noun(kind)}.", 403);
        if (session.Status != LiveSessionStatus.Scheduled)
            throw new DomainException("LIVE_NOT_CANCELLABLE", session.Status == LiveSessionStatus.Live
                ? $"This {Noun(kind)} is running. End it instead."
                : $"Only a {Noun(kind)} that hasn't started can be cancelled.", 409);

        var reason = NullIfBlank(request.Reason);
        if (reason is { Length: > 300 }) reason = reason[..300];
        session.Status = LiveSessionStatus.Cancelled;
        session.CancelReason = reason;
        Audit("LIVE_SESSION_CANCELLED", session, null, new { reason });

        if (session.ScheduledStartUtc.AddMinutes(session.DurationMinutes) > clock.UtcNow)
        {
            var what = await DescribeAsync(session, ct);
            await NotifyAsync(await InviteeUserIdsAsync(session, ct),
                kind == LiveSessionKind.ParentMeeting ? "Parent–teacher meeting cancelled" : "Online class cancelled",
                $"{what} on {When(session.ScheduledStartUtc)} was cancelled." + (reason is null ? string.Empty : $" Reason: {reason}"),
                $"live:{session.Id:N}:cancelled:", ct);
        }

        await db.SaveChangesAsync(ct);
        return await DtoAsync(session.Id, caller, ct);
    }

    // ───────────────────────── During and after the call ─────────────────────────

    public async Task<LiveSessionReportDto> GetReportAsync(LiveSessionKind kind, Guid id, CancellationToken ct = default)
    {
        var caller = await GetCallerAsync(ct);
        var session = await FindAsync(kind, id, tracking: false, ct);
        if (!Moderates(await SeatOfAsync(session, caller, ct)))
            throw new DomainException("FORBIDDEN", $"Only the host can see who joined this {Noun(kind)}.", 403);

        var now = clock.UtcNow;
        var participants = await db.LiveSessionParticipants.AsNoTracking().Where(p => p.LiveSessionId == session.Id).ToListAsync(ct);
        var attendees = new List<LiveAttendeeDto>();
        var listed = new HashSet<Guid>();

        if (kind == LiveSessionKind.OnlineClass && session.SectionId is Guid sectionId)
        {
            var students = await db.StudentEnrollments.AsNoTracking()
                .Where(e => e.SectionId == sectionId && e.AcademicYearId == session.AcademicYearId &&
                            e.Status == EnrollmentStatus.Active && e.Student.IsActive)
                .OrderBy(e => e.RollNumber)
                .Select(e => new { e.StudentId, e.Student.UserId, e.Student.FullName, e.RollNumber })
                .ToListAsync(ct);
            var marks = session.AttendanceSessionId is Guid sheetId
                ? await db.AttendanceRecords.AsNoTracking().Where(r => r.SessionId == sheetId).ToDictionaryAsync(r => r.StudentId, r => r.Status, ct)
                : new Dictionary<Guid, AttendanceStatus>();

            foreach (var st in students)
            {
                var p = participants.FirstOrDefault(x => x.UserId == st.UserId);
                if (p is not null) listed.Add(p.UserId);
                attendees.Add(Attendee(session, p, now, st.UserId, st.StudentId, st.FullName, RoleStudent, st.RollNumber,
                    marks.TryGetValue(st.StudentId, out var mark) ? mark : null));
            }
        }
        else if (kind == LiveSessionKind.ParentMeeting && session.StudentId is Guid studentId)
        {
            var parents = await db.ParentStudents.AsNoTracking()
                .Where(ps => ps.StudentId == studentId)
                .Select(ps => new { ps.Parent.UserId, ps.Parent.FullName })
                .ToListAsync(ct);
            foreach (var parent in parents)
            {
                var p = participants.FirstOrDefault(x => x.UserId == parent.UserId);
                if (p is not null) listed.Add(p.UserId);
                attendees.Add(Attendee(session, p, now, parent.UserId, null, parent.FullName, RoleParent, null, null));
            }
        }

        // The host, teachers and admins who came in come first.
        var others = participants
            .Where(p => !listed.Contains(p.UserId))
            .OrderBy(p => p.FirstJoinedAtUtc ?? p.JoinRequestedAtUtc)
            .Select(p => Attendee(session, p, now, p.UserId, p.StudentId, p.DisplayName, p.RoleCode, null, null));

        return new LiveSessionReportDto(await DtoAsync(session.Id, caller, ct), session.HasProviderEvents, others.Concat(attendees).ToList());
    }

    public async Task<int> MuteAsync(LiveSessionKind kind, Guid id, MuteLiveParticipantsRequest request, CancellationToken ct = default)
    {
        var (session, caller) = await RunningSessionForHostAsync(kind, id, ct);
        return await video.MuteMicrophonesAsync(
            session.RoomName,
            request.UserId?.ToString("N"),
            request.UserId is null ? caller.UserId.ToString("N") : null,
            ct);
    }

    public async Task RemoveParticipantAsync(LiveSessionKind kind, Guid id, Guid userId, CancellationToken ct = default)
    {
        var (session, caller) = await RunningSessionForHostAsync(kind, id, ct);
        if (userId == session.HostUserId || userId == caller.UserId)
            throw new DomainException("LIVE_CANNOT_REMOVE_HOST", "The host can't be removed.", 409);

        var participant = await db.LiveSessionParticipants.FirstOrDefaultAsync(p => p.LiveSessionId == session.Id && p.UserId == userId, ct)
            ?? throw new DomainException("LIVE_PARTICIPANT_NOT_FOUND", "That person hasn't joined.", 404);
        participant.RemovedAtUtc = clock.UtcNow;
        Audit("LIVE_PARTICIPANT_REMOVED", session, null, new { userId, participant.DisplayName });
        await db.SaveChangesAsync(ct);

        await video.RemoveParticipantAsync(session.RoomName, userId.ToString("N"), ct);
    }

    // ───────────────────────── Pickers ─────────────────────────

    public async Task<IReadOnlyList<MeetingStudentDto>> ListMeetingStudentsAsync(string? search, CancellationToken ct = default)
    {
        var caller = await GetCallerAsync(ct);
        if (!caller.IsAdmin && caller.TeacherId is null)
            throw new DomainException("FORBIDDEN", "Only teachers and admins can book parent meetings.", 403);

        var yearId = await ActiveYearIdAsync(ct);
        var q = db.StudentEnrollments.AsNoTracking()
            .Where(e => e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active && e.Student.IsActive);
        if (!caller.IsAdmin)
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
            var sections = scope.SectionIds.ToList();
            q = q.Where(e => sections.Contains(e.SectionId));
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            q = q.Where(e => e.Student.FullName.ToLower().Contains(term) || e.Student.AdmissionNumber.ToLower().Contains(term));
        }

        return await q
            .OrderBy(e => e.ClassRoom.SortOrder).ThenBy(e => e.Section.Name).ThenBy(e => e.Student.FullName)
            .Take(200)
            .Select(e => new MeetingStudentDto(
                e.StudentId, e.Student.FullName, e.Student.AdmissionNumber, e.ClassRoom.Name, e.Section.Name, e.RollNumber,
                e.Student.Parents.Count()))
            .ToListAsync(ct);
    }

    public async Task<LiveClassOptionsDto> GetClassOptionsAsync(CancellationToken ct = default)
    {
        var caller = await GetCallerAsync(ct);
        if (!caller.IsAdmin && caller.TeacherId is null)
            throw new DomainException("FORBIDDEN", "Only teachers and admins can hold online classes.", 403);

        var yearId = await ActiveYearIdAsync(ct);
        var pairs = await (
                from section in db.Sections
                join cs in db.ClassSubjects on section.ClassRoomId equals cs.ClassRoomId
                where cs.AcademicYearId == yearId && cs.Subject.IsActive
                select new
                {
                    SectionId = section.Id,
                    ClassRoomName = section.ClassRoom.Name,
                    section.ClassRoom.SortOrder,
                    SectionName = section.Name,
                    cs.SubjectId,
                    SubjectName = cs.Subject.Name
                })
            .ToListAsync(ct);

        if (!caller.IsAdmin)
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
            pairs = pairs.Where(p => scope.CanTeachSubjectInSection(p.SectionId, p.SubjectId)).ToList();
        }

        var sectionIds = pairs.Select(p => p.SectionId).Distinct().ToList();
        var counts = await db.StudentEnrollments.AsNoTracking()
            .Where(e => e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active && e.Student.IsActive && sectionIds.Contains(e.SectionId))
            .GroupBy(e => e.SectionId)
            .Select(g => new { SectionId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SectionId, x => x.Count, ct);

        var targets = pairs
            .OrderBy(p => p.SortOrder).ThenBy(p => p.SectionName).ThenBy(p => p.SubjectName)
            .Select(p => new LiveClassTargetDto(p.SectionId, p.ClassRoomName, p.SectionName, p.SubjectId, p.SubjectName,
                counts.TryGetValue(p.SectionId, out var n) ? n : 0))
            .ToList();

        var periods = new List<LivePeriodDto>();
        var tenantId = currentTenant.TenantId;
        if (caller.TeacherId is not null && tenantId is Guid tid && await modules.IsEnabledAsync(tid, InstituteModules.Timetable, ct))
        {
            var slots = await timetable.GetTodayClassesAsync(ct);
            var slotIds = slots.Select(s => s.Id).ToList();
            var dayStart = clock.UtcNow.Date;
            var dayEnd = dayStart.AddDays(1);
            var sessions = await db.LiveSessions.AsNoTracking()
                .Where(s => s.TimetableSlotId != null && slotIds.Contains(s.TimetableSlotId.Value) &&
                            s.ScheduledStartUtc >= dayStart && s.ScheduledStartUtc < dayEnd && s.Status != LiveSessionStatus.Cancelled)
                .OrderByDescending(s => s.ScheduledStartUtc)
                .Select(s => new { s.Id, s.TimetableSlotId, s.Status })
                .ToListAsync(ct);

            foreach (var slot in slots)
            {
                var booked = sessions.FirstOrDefault(s => s.TimetableSlotId == slot.Id);
                periods.Add(new LivePeriodDto(slot.Id, slot.SectionId, slot.ClassRoomName, slot.SectionName, slot.SubjectId, slot.SubjectName,
                    slot.PeriodNumber, slot.StartTime, slot.EndTime, slot.IsCancelled, booked?.Id, booked?.Status));
            }
        }

        var attendanceOn = tenantId is Guid t && await modules.IsEnabledAsync(t, InstituteModules.Attendance, ct);
        return new LiveClassOptionsDto(targets, periods, attendanceOn);
    }

    // ───────────────────────── Video service reports and clean-up ─────────────────────────

    public async Task<bool> HandleVideoEventAsync(VideoEvent videoEvent, CancellationToken ct = default)
    {
        LiveSession? session;
        using (currentTenant.BeginScope(null, bypass: true))
            session = await db.LiveSessions.FirstOrDefaultAsync(s => s.RoomName == videoEvent.RoomName, ct);
        if (session is null) return false;

        using var tenantScope = currentTenant.BeginScope(session.TenantId);
        var at = videoEvent.OccurredAtUtc;

        switch (videoEvent.Type)
        {
            case VideoEventTypes.RoomStarted:
                session.HasProviderEvents = true;
                break;

            case VideoEventTypes.ParticipantJoined:
            {
                session.HasProviderEvents = true;
                var p = await ParticipantForIdentityAsync(session.Id, videoEvent.Identity, ct);
                if (p is { IsOnline: false })
                {
                    p.IsOnline = true;
                    p.JoinCount++;
                    p.LastJoinedAtUtc = at;
                    p.FirstJoinedAtUtc ??= at;
                }
                break;
            }

            case VideoEventTypes.ParticipantLeft:
            case VideoEventTypes.ParticipantConnectionAborted:
            {
                var p = await ParticipantForIdentityAsync(session.Id, videoEvent.Identity, ct);
                if (p is { IsOnline: true }) CloseVisit(p, at);
                break;
            }

            case VideoEventTypes.RoomFinished:
                if (session.Status != LiveSessionStatus.Live) return true;
                await FinalizeAsync(session, closedByHost: false, ct, at);
                return true;

            default:
                return false;
        }

        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<int> RunHousekeepingAsync(CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var remindBefore = now.AddMinutes(LiveSessionRules.ReminderMinutes);
        List<(Guid Id, Guid TenantId)> overdue;
        List<(Guid Id, Guid TenantId)> startingSoon;

        using (currentTenant.BeginScope(null, bypass: true))
        {
            var live = await db.LiveSessions.AsNoTracking()
                .Where(s => s.Status == LiveSessionStatus.Live)
                .Select(s => new { s.Id, s.TenantId, s.ScheduledStartUtc, s.DurationMinutes })
                .ToListAsync(ct);
            overdue = live
                .Where(s => s.ScheduledStartUtc.AddMinutes(s.DurationMinutes + LiveSessionRules.OvertimeMinutes) <= now)
                .Select(s => (s.Id, s.TenantId))
                .ToList();

            startingSoon = (await db.LiveSessions.AsNoTracking()
                    .Where(s => s.Status == LiveSessionStatus.Scheduled && s.ScheduledStartUtc > now && s.ScheduledStartUtc <= remindBefore)
                    .Select(s => new { s.Id, s.TenantId })
                    .ToListAsync(ct))
                .Select(s => (s.Id, s.TenantId))
                .ToList();
        }

        var closed = 0;
        foreach (var (id, tenantId) in overdue)
        {
            using var scope = currentTenant.BeginScope(tenantId);
            var session = await db.LiveSessions.FirstOrDefaultAsync(s => s.Id == id, ct);
            if (session is not { Status: LiveSessionStatus.Live }) continue;
            await FinalizeAsync(session, closedByHost: true, ct);
            await TryCloseRoomAsync(session.RoomName, ct);
            closed++;
        }

        foreach (var (id, tenantId) in startingSoon)
        {
            using var scope = currentTenant.BeginScope(tenantId);
            var session = await db.LiveSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
            if (session is not { Status: LiveSessionStatus.Scheduled }) continue;
            var module = session.Kind == LiveSessionKind.ParentMeeting ? InstituteModules.ParentMeetings : InstituteModules.OnlineClasses;
            if (!await modules.IsEnabledAsync(tenantId, module, ct)) continue;

            var people = await InviteeUserIdsAsync(session, ct);
            people.Add(session.HostUserId);
            var what = await DescribeAsync(session, ct);
            await NotifyAsync(people, $"Starts in {LiveSessionRules.ReminderMinutes} minutes",
                $"{what} starts at {When(session.ScheduledStartUtc)}. Open ClassDesk to join.",
                $"live:{session.Id:N}:soon:", ct);
            await db.SaveChangesAsync(ct);
        }

        return closed;
    }

    // ───────────────────────── Inner workings ─────────────────────────

    private async Task StartAsync(LiveSession session, CancellationToken ct)
    {
        var maxPeople = LiveSessionRules.MeetingMaxParticipants;
        if (session.Kind == LiveSessionKind.OnlineClass && session.SectionId is Guid sectionId)
            maxPeople = await db.StudentEnrollments.CountAsync(e =>
                e.SectionId == sectionId && e.AcademicYearId == session.AcademicYearId && e.Status == EnrollmentStatus.Active, ct) + 10;

        // Create the call on the video service first: if that fails, nothing here changes.
        await video.CreateRoomAsync(session.RoomName,
            new VideoRoomOptions(maxPeople, LiveSessionRules.RoomEmptyTimeoutSeconds, LiveSessionRules.RoomDepartureTimeoutSeconds), ct);

        var reopened = session.Status == LiveSessionStatus.Ended;
        session.Status = LiveSessionStatus.Live;
        session.StartedAtUtc ??= clock.UtcNow;
        session.EndedAtUtc = null;
        session.ClosedByHost = false;
        Audit(reopened ? "LIVE_SESSION_REOPENED" : "LIVE_SESSION_STARTED", session, null, new { session.Kind });

        if (reopened) return;
        var what = await DescribeAsync(session, ct);
        await NotifyAsync(await InviteeUserIdsAsync(session, ct),
            session.Kind == LiveSessionKind.ParentMeeting ? "Your meeting has started" : "Your online class has started",
            $"{what} has started. Open ClassDesk to join.",
            $"live:{session.Id:N}:started:", ct);
    }

    /// <summary>Ends a running call: closes everyone's visit and fills in attendance for online classes.</summary>
    private async Task FinalizeAsync(LiveSession session, bool closedByHost, CancellationToken ct, DateTime? at = null)
    {
        var endedAt = at ?? clock.UtcNow;
        var participants = await db.LiveSessionParticipants.Where(p => p.LiveSessionId == session.Id).ToListAsync(ct);
        foreach (var p in participants.Where(p => p.IsOnline)) CloseVisit(p, endedAt);

        session.Status = LiveSessionStatus.Ended;
        session.EndedAtUtc = endedAt;
        session.ClosedByHost = closedByHost;
        // A call nobody got into (the host pressed Start but never connected, and the video service closed the
        // empty room) didn't happen: leave attendance alone rather than mark the whole class absent.
        var anyoneConnected = !session.HasProviderEvents || participants.Any(p => p.FirstJoinedAtUtc.HasValue);
        if (anyoneConnected) await FillAttendanceAsync(session, participants, ct);
        Audit("LIVE_SESSION_ENDED", session, null, new { closedByHost, session.AttendanceSessionId });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Online class: marks the period's attendance from who joined. Students who joined become Present (Late when
    /// they joined more than <see cref="LiveSessionRules.LateAfterMinutes"/> minutes after the start); the rest
    /// become Absent, or Leave when an approved leave covers the day. What a teacher already marked is kept,
    /// except that Absent becomes Present for a student who did join.
    /// </summary>
    private async Task FillAttendanceAsync(LiveSession session, IReadOnlyList<LiveSessionParticipant> participants, CancellationToken ct)
    {
        if (session.Kind != LiveSessionKind.OnlineClass || !session.AutoAttendance ||
            session.SectionId is not Guid sectionId || session.AcademicYearId is not Guid yearId)
            return;
        if (!await modules.IsEnabledAsync(session.TenantId, InstituteModules.Attendance, ct)) return;

        var classStart = session.StartedAtUtc ?? session.ScheduledStartUtc;
        var date = DateOnly.FromDateTime(classStart);
        var configured = (await db.Settings.Where(s => s.Key == "attendance.mode").Select(s => s.ValueJson).FirstOrDefaultAsync(ct))
            ?.Trim('"', ' ').ToUpperInvariant() ?? "BOTH";
        var mode = configured == "DAILY" || session.SubjectId is null ? AttendanceMode.Daily : AttendanceMode.PeriodWise;
        if (mode == AttendanceMode.Daily && configured == "PERIOD_WISE") return;
        var subjectId = mode == AttendanceMode.PeriodWise ? session.SubjectId : null;
        var slotId = mode == AttendanceMode.PeriodWise ? session.TimetableSlotId : null;

        if (mode == AttendanceMode.PeriodWise)
        {
            var (isCancelled, _) = await PeriodCancellations.GetAttendanceBlockAsync(db, yearId, sectionId, subjectId, slotId, date, ct);
            if (isCancelled) return;
        }

        var sheet = await db.AttendanceSessions.FirstOrDefaultAsync(a =>
            a.AcademicYearId == yearId && a.SectionId == sectionId && a.AttendanceDate == date && a.Mode == mode &&
            (mode == AttendanceMode.Daily || (a.SubjectId == subjectId && a.TimetableSlotId == slotId)), ct);
        var records = new Dictionary<Guid, AttendanceRecord>();
        if (sheet is null)
        {
            var markedBy = session.TeacherId
                ?? await db.Teachers.Where(t => t.UserId == session.HostUserId).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct)
                ?? await db.Teachers.Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
            if (markedBy is null) return;

            var editRaw = await db.Settings.Where(s => s.Key == "attendance.teacherEditWindowHours").Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
            var editHours = editRaw is not null && decimal.TryParse(editRaw.Trim('"'), NumberStyles.Number, CultureInfo.InvariantCulture, out var h) ? h : 24m;
            sheet = new AttendanceSession
            {
                AcademicYearId = yearId,
                SectionId = sectionId,
                SubjectId = subjectId,
                TimetableSlotId = slotId,
                MarkedByTeacherId = markedBy.Value,
                Mode = mode,
                AttendanceDate = date,
                LockedAtUtc = clock.UtcNow.AddHours((double)editHours)
            };
            db.AttendanceSessions.Add(sheet);
        }
        else
        {
            records = await db.AttendanceRecords.Where(r => r.SessionId == sheet.Id).ToDictionaryAsync(r => r.StudentId, ct);
        }

        var studentIds = await db.StudentEnrollments
            .Where(e => e.SectionId == sectionId && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active && e.Student.IsActive)
            .Select(e => e.StudentId)
            .ToListAsync(ct);
        var firstJoins = participants
            .Where(p => p.StudentId.HasValue)
            .Select(p => new { StudentId = p.StudentId!.Value, At = session.HasProviderEvents ? p.FirstJoinedAtUtc : p.JoinRequestedAtUtc })
            .Where(x => x.At.HasValue)
            .GroupBy(x => x.StudentId)
            .ToDictionary(g => g.Key, g => g.Min(x => x.At!.Value));
        var leaves = await db.LeaveRequests.AsNoTracking()
            .Where(l => l.Status == LeaveRequestStatus.Approved && l.FromDate <= date && l.ToDate >= date && studentIds.Contains(l.StudentId))
            .Select(l => new { l.StudentId, l.Id })
            .ToListAsync(ct);
        var lateAfter = classStart.AddMinutes(LiveSessionRules.LateAfterMinutes);

        foreach (var studentId in studentIds)
        {
            var joined = firstJoins.TryGetValue(studentId, out var firstJoin);
            var joinedStatus = joined && firstJoin > lateAfter ? AttendanceStatus.Late : AttendanceStatus.Present;

            if (records.TryGetValue(studentId, out var existing))
            {
                if (joined && existing.Status == AttendanceStatus.Absent)
                {
                    existing.Status = joinedStatus;
                    existing.Remarks ??= "Joined the online class";
                }
                continue;
            }

            var leaveId = leaves.FirstOrDefault(l => l.StudentId == studentId)?.Id;
            db.AttendanceRecords.Add(new AttendanceRecord
            {
                SessionId = sheet.Id,
                StudentId = studentId,
                Status = joined ? joinedStatus : leaveId.HasValue ? AttendanceStatus.Leave : AttendanceStatus.Absent,
                Remarks = joined ? "Joined the online class" : null,
                MarkedViaLeaveId = joined ? null : leaveId
            });
        }

        session.AttendanceSessionId = sheet.Id;
        Audit("ATTENDANCE_FILLED_FROM_ONLINE_CLASS", session, null, new { sheetId = sheet.Id, date, mode, joined = firstJoins.Count, students = studentIds.Count });
    }

    private static void CloseVisit(LiveSessionParticipant p, DateTime at)
    {
        if (p.LastJoinedAtUtc is DateTime since && at > since)
            p.TotalSeconds += (int)Math.Round((at - since).TotalSeconds);
        p.IsOnline = false;
        p.LastLeftAtUtc = at;
    }

    private async Task<LiveSessionParticipant?> ParticipantForIdentityAsync(Guid sessionId, string? identity, CancellationToken ct) =>
        Guid.TryParseExact(identity, "N", out var userId)
            ? await db.LiveSessionParticipants.FirstOrDefaultAsync(p => p.LiveSessionId == sessionId && p.UserId == userId, ct)
            : null;

    private async Task TryCloseRoomAsync(string roomName, CancellationToken ct)
    {
        try
        {
            await video.CloseRoomAsync(roomName, ct);
        }
        catch (DomainException)
        {
            // The video service closes an empty call by itself shortly after; ClassDesk already shows it as ended.
        }
    }

    private async Task<(LiveSession Session, Caller Caller)> RunningSessionForHostAsync(LiveSessionKind kind, Guid id, CancellationToken ct)
    {
        var caller = await GetCallerAsync(ct);
        var session = await FindAsync(kind, id, tracking: false, ct);
        if (!Moderates(await SeatOfAsync(session, caller, ct)))
            throw new DomainException("FORBIDDEN", $"Only the host can do this in the {Noun(kind)}.", 403);
        if (session.Status != LiveSessionStatus.Live)
            throw new DomainException("LIVE_NOT_RUNNING", $"This {Noun(kind)} isn't running.", 409);
        return (session, caller);
    }

    private async Task<Caller> GetCallerAsync(CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var isAdmin = TeacherScopeHelper.IsAdmin(currentUser);
        var name = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        var teacherId = await db.Teachers.Where(t => t.UserId == userId && t.IsActive).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
        Guid? studentId = currentUser.IsInRole(RoleCodes.Student)
            ? await db.Students.Where(s => s.UserId == userId && s.IsActive).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct)
            : null;
        Guid? parentId = currentUser.IsInRole(RoleCodes.Parent)
            ? await db.Parents.Where(p => p.UserId == userId).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct)
            : null;
        return new Caller(userId, string.IsNullOrWhiteSpace(name) ? (isAdmin ? "Admin" : "ClassDesk user") : name.Trim(),
            isAdmin, teacherId, studentId, parentId);
    }

    private async Task<Seat> SeatOfAsync(LiveSession session, Caller caller, CancellationToken ct)
    {
        if (session.HostUserId == caller.UserId) return Seat.Host;
        if (caller.TeacherId is Guid teacherId && session.TeacherId == teacherId) return Seat.Teacher;
        if (caller.IsAdmin) return Seat.Admin;

        if (session.Kind == LiveSessionKind.OnlineClass && caller.StudentId is Guid studentId && session.SectionId is Guid sectionId &&
            await db.StudentEnrollments.AnyAsync(e => e.StudentId == studentId && e.SectionId == sectionId &&
                                                      e.AcademicYearId == session.AcademicYearId && e.Status == EnrollmentStatus.Active, ct))
            return Seat.Student;

        if (session.Kind == LiveSessionKind.ParentMeeting && caller.ParentId is Guid parentId && session.StudentId is Guid childId &&
            await db.ParentStudents.AnyAsync(ps => ps.ParentId == parentId && ps.StudentId == childId, ct))
            return Seat.Parent;

        return Seat.None;
    }

    private static bool Moderates(Seat seat) => seat is Seat.Host or Seat.Teacher or Seat.Admin;

    private async Task<(Guid SectionId, Guid YearId)?> StudentSectionAsync(Caller caller, CancellationToken ct)
    {
        if (caller.StudentId is not Guid studentId) return null;
        var yearId = await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);
        if (yearId is null) return null;
        var sectionId = await db.StudentEnrollments
            .Where(e => e.StudentId == studentId && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active)
            .Select(e => (Guid?)e.SectionId)
            .FirstOrDefaultAsync(ct);
        return sectionId is Guid s ? (s, yearId.Value) : null;
    }

    private async Task<LiveSession> FindAsync(LiveSessionKind kind, Guid id, bool tracking, CancellationToken ct)
    {
        var q = tracking ? db.LiveSessions : db.LiveSessions.AsNoTracking();
        return await q.FirstOrDefaultAsync(s => s.Id == id && s.Kind == kind, ct)
            ?? throw new DomainException("LIVE_SESSION_NOT_FOUND",
                kind == LiveSessionKind.ParentMeeting ? "Meeting not found." : "Online class not found.", 404);
    }

    private async Task<LiveSessionDto> DtoAsync(Guid id, Caller caller, CancellationToken ct)
    {
        var row = await Project(db.LiveSessions.AsNoTracking().Where(s => s.Id == id)).FirstAsync(ct);
        return Map(row, caller, clock.UtcNow);
    }

    private static IQueryable<Row> Project(IQueryable<LiveSession> q) =>
        q.Select(s => new Row(
            s,
            s.Teacher != null ? s.Teacher.FullName : null,
            s.Student != null ? s.Student.FullName : null,
            s.Section != null ? s.Section.ClassRoom.Name : null,
            s.Section != null ? s.Section.Name : null,
            s.Subject != null ? s.Subject.Name : null,
            s.Participants.Count(p =>
                (p.RoleCode == RoleStudent || p.RoleCode == RoleParent) &&
                (p.FirstJoinedAtUtc != null || (!s.HasProviderEvents && p.JoinRequestedAtUtc != null)))));

    private static LiveSessionDto Map(Row r, Caller caller, DateTime now)
    {
        var s = r.S;
        var moderator = IsModerator(s, caller);
        return new LiveSessionDto(
            s.Id, s.Kind, s.Status, s.Title, s.Agenda,
            s.ScheduledStartUtc, EndOf(s), s.DurationMinutes, s.StartedAtUtc, s.EndedAtUtc,
            s.HostName, r.TeacherName, s.StudentId, r.StudentName,
            s.SectionId, r.ClassRoomName, r.SectionName, s.SubjectId, r.SubjectName, s.TimetableSlotId,
            s.AutoAttendance, s.AttendanceSessionId.HasValue, s.CancelReason,
            IsMissed: s.Status == LiveSessionStatus.Scheduled && EndOf(s) <= now,
            CanStart: moderator && CanStartAt(s, now),
            CanJoin: s.Status == LiveSessionStatus.Live,
            CanManage: moderator,
            JoinedCount: r.JoinedCount);
    }

    private static LiveAttendeeDto Attendee(
        LiveSession session, LiveSessionParticipant? p, DateTime now, Guid? userId, Guid? studentId, string name, string role,
        string? rollNumber, AttendanceStatus? attendance)
    {
        var joined = p is not null && (session.HasProviderEvents ? p.FirstJoinedAtUtc.HasValue : p.JoinRequestedAtUtc.HasValue);
        var seconds = p?.TotalSeconds ?? 0;
        if (p is { IsOnline: true, LastJoinedAtUtc: DateTime since } && now > since) seconds += (int)(now - since).TotalSeconds;
        return new LiveAttendeeDto(
            userId, studentId, name, role, rollNumber, joined,
            session.HasProviderEvents ? p?.FirstJoinedAtUtc : p?.JoinRequestedAtUtc,
            p?.LastLeftAtUtc,
            (int)Math.Round(seconds / 60.0),
            p?.IsOnline == true,
            p?.RemovedAtUtc is not null,
            attendance);
    }

    private static bool IsUpcoming(LiveSession s, DateTime now, bool moderator) =>
        s.Status == LiveSessionStatus.Live ||
        (s.Status == LiveSessionStatus.Scheduled && EndOf(s) > now) ||
        // Closed because everyone dropped out: stays on the host's list, ready to restart, until its booked end.
        // Everyone else sees it again once it is restarted.
        (moderator && s.Status == LiveSessionStatus.Ended && !s.ClosedByHost && EndOf(s) > now);

    /// <summary>The caller runs this call: its host, its teacher, or an admin.</summary>
    private static bool IsModerator(LiveSession s, Caller caller) =>
        s.HostUserId == caller.UserId || (caller.TeacherId is Guid t && s.TeacherId == t) || caller.IsAdmin;

    private static bool CanStartAt(LiveSession s, DateTime now) => s.Status switch
    {
        LiveSessionStatus.Scheduled => now >= s.ScheduledStartUtc.AddMinutes(-LiveSessionRules.EarlyStartMinutes) && now < EndOf(s),
        // Closed because everyone dropped out (not ended by the host): may be reopened until the booked end.
        LiveSessionStatus.Ended => !s.ClosedByHost && now < EndOf(s),
        _ => false
    };

    private static DateTime EndOf(LiveSession s) => s.ScheduledStartUtc.AddMinutes(s.DurationMinutes);

    private static string Noun(LiveSessionKind kind) => kind == LiveSessionKind.ParentMeeting ? "meeting" : "class";

    private static DomainException NotInvited(LiveSessionKind kind) => new("LIVE_NOT_INVITED",
        kind == LiveSessionKind.ParentMeeting ? "You are not invited to this meeting." : "You are not part of this class.", 403);

    private static string RoomNameFor(LiveSession session) => $"cd-{session.Id:N}";

    private DateTime CheckStart(DateTime value)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
        var now = clock.UtcNow;
        if (utc < now.AddMinutes(-5))
            throw new DomainException("LIVE_START_IN_PAST", "Choose a start time that hasn't passed yet.", 400);
        if (utc > now.AddDays(LiveSessionRules.MaxDaysAhead))
            throw new DomainException("LIVE_START_TOO_FAR", $"Choose a date within the next {LiveSessionRules.MaxDaysAhead} days.", 400);
        return utc;
    }

    private async Task<Guid> ActiveYearIdAsync(CancellationToken ct) =>
        await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct)
        ?? throw new DomainException("ACADEMIC_YEAR_MISSING", "Set up the current academic year first.", 409);

    private async Task<List<Guid>> InviteeUserIdsAsync(LiveSession session, CancellationToken ct) => session.Kind switch
    {
        LiveSessionKind.ParentMeeting when session.StudentId is Guid studentId => await ParentUserIdsAsync(studentId, ct),
        LiveSessionKind.OnlineClass when session.SectionId is Guid sectionId => await StudentUserIdsAsync(sectionId, session.AcademicYearId, ct),
        _ => []
    };

    private Task<List<Guid>> ParentUserIdsAsync(Guid studentId, CancellationToken ct) =>
        db.ParentStudents.Where(ps => ps.StudentId == studentId).Select(ps => ps.Parent.UserId).Distinct().ToListAsync(ct);

    private Task<List<Guid>> StudentUserIdsAsync(Guid sectionId, Guid? yearId, CancellationToken ct) =>
        db.StudentEnrollments
            .Where(e => e.SectionId == sectionId && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active && e.Student.IsActive)
            .Select(e => e.Student.UserId)
            .Distinct()
            .ToListAsync(ct);

    /// <summary>"The meeting about Aarav Sharma" / "Maths online class (Grade 9 A)" — for notifications.</summary>
    private async Task<string> DescribeAsync(LiveSession session, CancellationToken ct)
    {
        if (session.Kind == LiveSessionKind.ParentMeeting)
        {
            var student = session.StudentId is Guid id
                ? await db.Students.Where(s => s.Id == id).Select(s => s.FullName).FirstOrDefaultAsync(ct)
                : null;
            return student is null ? $"The meeting with {session.HostName}" : $"The meeting about {student} with {session.HostName}";
        }

        var subject = session.SubjectId is Guid subjectId
            ? await db.Subjects.Where(s => s.Id == subjectId).Select(s => s.Name).FirstOrDefaultAsync(ct)
            : null;
        return $"{(string.IsNullOrWhiteSpace(session.Title) ? subject ?? "The" : session.Title)} online class with {session.HostName}";
    }

    /// <summary>In-app notifications, each person at most once per call and event.</summary>
    private async Task NotifyAsync(IEnumerable<Guid> userIds, string title, string body, string dedupPrefix, CancellationToken ct)
    {
        var people = userIds.Distinct().ToList();
        if (people.Count == 0) return;
        var alreadySent = (await db.NotificationLogs
                .Where(n => n.DedupKey != null && n.DedupKey.StartsWith(dedupPrefix))
                .Select(n => n.DedupKey!)
                .ToListAsync(ct))
            .ToHashSet();

        foreach (var userId in people)
        {
            var key = $"{dedupPrefix}{userId:N}";
            if (alreadySent.Contains(key)) continue;
            await notifications.SendAsync(userId, NotificationChannel.Push, title, body, key, ct);
        }
    }

    /// <summary>"Sat 28 Dec, 5:30 PM" in Indian time.</summary>
    private static string When(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), India).ToString("ddd d MMM, h:mm tt", CultureInfo.InvariantCulture);

    private static TimeZoneInfo FindIndiaTimeZone()
    {
        foreach (var id in new[] { "Asia/Kolkata", "India Standard Time" })
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)) return zone;
        return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromMinutes(330), "India Standard Time", "India Standard Time");
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void Audit(string action, LiveSession session, object? oldValues, object? newValues)
    {
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = currentUser.UserId,
            Action = action,
            EntityType = nameof(LiveSession),
            EntityId = session.Id.ToString(),
            OldValuesJson = oldValues is null ? null : JsonSerializer.Serialize(oldValues),
            NewValuesJson = newValues is null ? null : JsonSerializer.Serialize(newValues),
            IpAddress = currentUser.IpAddress,
            CorrelationId = currentUser.CorrelationId,
            OccurredAtUtc = clock.UtcNow
        });
    }
}
