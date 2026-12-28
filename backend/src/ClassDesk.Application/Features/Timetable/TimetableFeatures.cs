using System.Globalization;
using System.Text.Json;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Entities.Operations;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Timetable;

/// <summary>One period of the weekly timetable.</summary>
/// <param name="IsCancelled">True when an admin has cancelled this period for <paramref name="OccursOn"/>.</param>
/// <param name="CancelReason">The reason the admin gave. It is shown to students, parents and teachers.</param>
/// <param name="OccursOn">
/// The date the substitute / cancellation details refer to. Only set when the caller passed a date:
/// each period is matched to its next occurrence on or after that date (so within the coming 7 days).
/// </param>
public sealed record TimetableSlotDto(
    Guid Id,
    Guid AcademicYearId,
    Guid SectionId,
    string ClassRoomName,
    string SectionName,
    Guid SubjectId,
    string SubjectCode,
    string SubjectName,
    Guid TeacherId,
    string TeacherName,
    DayOfWeek DayOfWeek,
    int PeriodNumber,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string? Room,
    Guid? SubstituteTeacherId = null,
    string? SubstituteTeacherName = null,
    bool IsSubstituted = false,
    bool IsCancelled = false,
    string? CancelReason = null,
    DateOnly? OccursOn = null);

public sealed record SaveTimetableSlotRequest(
    Guid AcademicYearId,
    Guid SectionId,
    Guid SubjectId,
    Guid TeacherId,
    DayOfWeek DayOfWeek,
    int PeriodNumber,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string? Room = null);

/// <summary>
/// A change to one period on one date: a substitute teacher (<see cref="SubstitutionStatus.Assigned"/>)
/// or a cancelled period (<see cref="SubstitutionStatus.Cancelled"/>, no substitute).
/// </summary>
public sealed record TimetableSubstitutionDto(
    Guid Id,
    Guid TimetableSlotId,
    DateOnly SubstitutionDate,
    DayOfWeek DayOfWeek,
    int PeriodNumber,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string ClassRoomName,
    string SectionName,
    string SubjectName,
    Guid OriginalTeacherId,
    string OriginalTeacherName,
    Guid? SubstituteTeacherId,
    string? SubstituteTeacherName,
    string? Reason,
    SubstitutionStatus Status,
    string? ChangedByName = null,
    DateTime? ChangedAtUtc = null);

public sealed record CreateSubstitutionRequest(
    Guid TimetableSlotId,
    DateOnly SubstitutionDate,
    Guid SubstituteTeacherId,
    string? Reason = null);

/// <summary>Admin request to call off one period on one date.</summary>
/// <param name="NotifyStudentsAndParents">
/// Push a message to the class's students and their parents. The teachers involved are always told.
/// </param>
public sealed record CancelPeriodRequest(
    Guid TimetableSlotId,
    DateOnly Date,
    string Reason,
    bool NotifyStudentsAndParents = true);

public sealed record FreeTeacherDto(Guid Id, string EmployeeCode, string FullName);

public sealed class SaveTimetableSlotValidator : AbstractValidator<SaveTimetableSlotRequest>
{
    public SaveTimetableSlotValidator()
    {
        RuleFor(x => x.AcademicYearId).NotEmpty();
        RuleFor(x => x.SectionId).NotEmpty();
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.TeacherId).NotEmpty();
        RuleFor(x => x.PeriodNumber).InclusiveBetween(1, 12);
        RuleFor(x => x.EndTime).GreaterThan(x => x.StartTime).WithMessage("End time must be after start time.");
        RuleFor(x => x.Room).MaximumLength(50);
    }
}

public sealed class CreateSubstitutionValidator : AbstractValidator<CreateSubstitutionRequest>
{
    public CreateSubstitutionValidator()
    {
        RuleFor(x => x.TimetableSlotId).NotEmpty();
        RuleFor(x => x.SubstituteTeacherId).NotEmpty();
        RuleFor(x => x.Reason).MaximumLength(300);
    }
}

public sealed class CancelPeriodValidator : AbstractValidator<CancelPeriodRequest>
{
    public CancelPeriodValidator()
    {
        RuleFor(x => x.TimetableSlotId).NotEmpty();
        RuleFor(x => x.Date).NotEmpty();
        RuleFor(x => x.Reason)
            .Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("Add a reason so students and parents know why the period is cancelled.")
            .MaximumLength(300);
    }
}

public static class TimeOverlapHelper
{
    public static bool Overlaps(TimeOnly startA, TimeOnly endA, TimeOnly startB, TimeOnly endB) =>
        startA < endB && startB < endA;
}

/// <summary>
/// Shared rules for periods an admin has cancelled for a date. A cancellation is stored as a
/// <see cref="TimetableSubstitution"/> with <see cref="SubstitutionStatus.Cancelled"/> and no substitute.
/// </summary>
public static class PeriodCancellations
{
    /// <summary>The first date on or after <paramref name="from"/> that falls on <paramref name="day"/>.</summary>
    public static DateOnly NextOccurrence(DateOnly from, DayOfWeek day) =>
        from.AddDays(((int)day - (int)from.DayOfWeek + 7) % 7);

    /// <summary>
    /// Whether period-wise attendance must be refused for a date because the class is cancelled.
    /// Attendance is saved per subject, so with no specific period the subject counts as cancelled only when
    /// it has periods that day and every one of them is cancelled. Unscheduled (extra) classes are never blocked.
    /// </summary>
    public static async Task<(bool IsCancelled, string? Reason)> GetAttendanceBlockAsync(
        IAppDbContext db, Guid academicYearId, Guid sectionId, Guid? subjectId, Guid? timetableSlotId, DateOnly date, CancellationToken ct)
    {
        if (!subjectId.HasValue && !timetableSlotId.HasValue) return (false, null);

        var day = date.DayOfWeek;
        var slotIds = await db.TimetableSlots.AsNoTracking()
            .Where(s => s.AcademicYearId == academicYearId && s.SectionId == sectionId && s.DayOfWeek == day)
            .Where(s => timetableSlotId.HasValue ? s.Id == timetableSlotId.Value : s.SubjectId == subjectId!.Value)
            .Select(s => s.Id)
            .ToListAsync(ct);
        if (slotIds.Count == 0) return (false, null);

        var cancelled = await db.TimetableSubstitutions.AsNoTracking()
            .Where(x => x.SubstitutionDate == date && x.Status == SubstitutionStatus.Cancelled && slotIds.Contains(x.TimetableSlotId))
            .Select(x => new { x.TimetableSlotId, x.Reason })
            .ToListAsync(ct);
        if (cancelled.Select(c => c.TimetableSlotId).Distinct().Count() < slotIds.Count) return (false, null);

        return (true, cancelled.Select(c => c.Reason).FirstOrDefault(r => !string.IsNullOrWhiteSpace(r)));
    }
}

public interface ITimetableService
{
    Task<IReadOnlyList<TimetableSlotDto>> GetSectionTimetableAsync(Guid sectionId, Guid? academicYearId = null, DateOnly? date = null, CancellationToken ct = default);
    Task<IReadOnlyList<TimetableSlotDto>> GetTeacherTimetableAsync(Guid teacherId, Guid? academicYearId = null, DateOnly? date = null, CancellationToken ct = default);
    Task<IReadOnlyList<TimetableSlotDto>> GetMyTimetableAsync(Guid? academicYearId = null, DateOnly? date = null, CancellationToken ct = default);
    Task<IReadOnlyList<TimetableSlotDto>> GetTodayClassesAsync(CancellationToken ct = default);
    Task<TimetableSlotDto> CreateSlotAsync(SaveTimetableSlotRequest request, CancellationToken ct = default);
    Task<TimetableSlotDto> UpdateSlotAsync(Guid id, SaveTimetableSlotRequest request, CancellationToken ct = default);
    Task DeleteSlotAsync(Guid id, CancellationToken ct = default);

    /// <summary>Substitute teachers only (cancelled periods are left out, so older apps keep working).</summary>
    Task<IReadOnlyList<TimetableSubstitutionDto>> GetSubstitutionsAsync(DateOnly? date = null, Guid? academicYearId = null, CancellationToken ct = default);
    Task<IReadOnlyList<FreeTeacherDto>> GetFreeTeachersAsync(Guid academicYearId, DateOnly date, TimeOnly startTime, TimeOnly endTime, CancellationToken ct = default);
    Task<TimetableSubstitutionDto> CreateSubstitutionAsync(CreateSubstitutionRequest request, CancellationToken ct = default);
    Task DeleteSubstitutionAsync(Guid id, CancellationToken ct = default);

    /// <summary>Substitutes and cancelled periods together, for one date or a date range.</summary>
    Task<IReadOnlyList<TimetableSubstitutionDto>> GetChangesAsync(DateOnly? date = null, DateOnly? from = null, DateOnly? to = null, Guid? academicYearId = null, CancellationToken ct = default);
    Task<TimetableSubstitutionDto> CancelPeriodAsync(CancelPeriodRequest request, CancellationToken ct = default);
    Task RestorePeriodAsync(Guid id, bool notifyStudentsAndParents = true, CancellationToken ct = default);
}

public sealed class TimetableService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    INotificationSender notificationSender) : ITimetableService
{
    /// <summary>
    /// The institute's "today". Dates carry no time zone, so this is the UTC date, which is never
    /// later than the date in India: a period cancelled for "today" is never wrongly refused as past.
    /// </summary>
    private DateOnly Today => DateOnly.FromDateTime(clock.UtcNow);

    public async Task<IReadOnlyList<TimetableSlotDto>> GetSectionTimetableAsync(
        Guid sectionId, Guid? academicYearId = null, DateOnly? date = null, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        var slots = await BaseSlotsQuery(yearId)
            .Where(s => s.SectionId == sectionId)
            .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodNumber).ThenBy(s => s.StartTime)
            .ToListAsync(ct);

        return await MapWithSubstitutionsAsync(slots, date, ct);
    }

    public async Task<IReadOnlyList<TimetableSlotDto>> GetTeacherTimetableAsync(
        Guid teacherId, Guid? academicYearId = null, DateOnly? date = null, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        var slots = await BaseSlotsQuery(yearId)
            .Where(s => s.TeacherId == teacherId)
            .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodNumber).ThenBy(s => s.StartTime)
            .ToListAsync(ct);

        return await MapWithSubstitutionsAsync(slots, date, ct);
    }

    public async Task<IReadOnlyList<TimetableSlotDto>> GetMyTimetableAsync(Guid? academicYearId = null, DateOnly? date = null, CancellationToken ct = default)
    {
        var userId = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var yearId = await ResolveYearIdAsync(academicYearId, ct);

        if (currentUser.IsInRole(RoleCodes.Teacher))
        {
            var teacherId = await db.Teachers.Where(t => t.UserId == userId).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
            if (!teacherId.HasValue) return [];
            return await GetTeacherTimetableAsync(teacherId.Value, yearId, date, ct);
        }

        if (currentUser.IsInRole(RoleCodes.Student))
        {
            var sectionId = await db.StudentEnrollments
                .Where(e => e.Student.UserId == userId && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active)
                .Select(e => (Guid?)e.SectionId)
                .FirstOrDefaultAsync(ct);
            if (!sectionId.HasValue) return [];
            return await GetSectionTimetableAsync(sectionId.Value, yearId, date, ct);
        }

        return [];
    }

    public async Task<IReadOnlyList<TimetableSlotDto>> GetTodayClassesAsync(CancellationToken ct = default)
    {
        var today = Today;
        var day = today.DayOfWeek;
        var userId = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var yearId = await ResolveYearIdAsync(null, ct);

        if (currentUser.IsInRole(RoleCodes.Student))
        {
            var sectionId = await db.StudentEnrollments
                .Where(e => e.Student.UserId == userId && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active)
                .Select(e => (Guid?)e.SectionId)
                .FirstOrDefaultAsync(ct);
            if (!sectionId.HasValue) return [];
            var slots = await BaseSlotsQuery(yearId)
                .Where(s => s.SectionId == sectionId.Value && s.DayOfWeek == day)
                .OrderBy(s => s.StartTime).ToListAsync(ct);
            return await MapWithSubstitutionsAsync(slots, today, ct);
        }

        if (currentUser.IsInRole(RoleCodes.Teacher))
        {
            var teacherId = await db.Teachers.Where(t => t.UserId == userId).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
            if (!teacherId.HasValue) return [];

            // Regular slots taught by teacher + any slots they are substituting today
            var subSlotIds = await db.TimetableSubstitutions
                .Where(sub => sub.SubstitutionDate == today && sub.SubstituteTeacherId == teacherId.Value && sub.Status == SubstitutionStatus.Assigned)
                .Select(sub => sub.TimetableSlotId)
                .ToListAsync(ct);

            var slots = await BaseSlotsQuery(yearId)
                .Where(s => (s.TeacherId == teacherId.Value && s.DayOfWeek == day) || subSlotIds.Contains(s.Id))
                .OrderBy(s => s.StartTime).ToListAsync(ct);
            return await MapWithSubstitutionsAsync(slots, today, ct);
        }

        return [];
    }

    public async Task<TimetableSlotDto> CreateSlotAsync(SaveTimetableSlotRequest request, CancellationToken ct = default)
    {
        await ValidateNoClashesAsync(request, excludeSlotId: null, ct);

        var slot = new TimetableSlot
        {
            AcademicYearId = request.AcademicYearId,
            SectionId = request.SectionId,
            SubjectId = request.SubjectId,
            TeacherId = request.TeacherId,
            DayOfWeek = request.DayOfWeek,
            PeriodNumber = request.PeriodNumber,
            StartTime = request.StartTime,
            EndTime = request.EndTime,
            Room = request.Room?.Trim()
        };
        db.TimetableSlots.Add(slot);
        Audit("TIMETABLE_SLOT_CREATED", nameof(TimetableSlot), slot.Id.ToString(), null, request);
        await NotifySectionStudentsAsync(slot.SectionId, slot.AcademicYearId, "Timetable Updated",
            $"A new class has been scheduled on {slot.DayOfWeek} (Period {slot.PeriodNumber}, {slot.StartTime:HH\\:mm}–{slot.EndTime:HH\\:mm}).", ct);
        await db.SaveChangesAsync(ct);

        var loaded = await BaseSlotsQuery(slot.AcademicYearId).FirstAsync(s => s.Id == slot.Id, ct);
        return (await MapWithSubstitutionsAsync([loaded], null, ct))[0];
    }

    public async Task<TimetableSlotDto> UpdateSlotAsync(Guid id, SaveTimetableSlotRequest request, CancellationToken ct = default)
    {
        var slot = await db.TimetableSlots.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new DomainException("SLOT_NOT_FOUND", "Timetable slot not found.", 404);

        await ValidateNoClashesAsync(request, excludeSlotId: id, ct);

        // Substitutes and cancellations planned for this period belong to its old day / class.
        if (slot.DayOfWeek != request.DayOfWeek || slot.SectionId != request.SectionId)
            await ClearUpcomingChangesAsync(slot.Id, ct);

        var old = new { slot.SubjectId, slot.TeacherId, slot.DayOfWeek, slot.PeriodNumber, slot.StartTime, slot.EndTime, slot.Room };
        slot.SectionId = request.SectionId;
        slot.SubjectId = request.SubjectId;
        slot.TeacherId = request.TeacherId;
        slot.DayOfWeek = request.DayOfWeek;
        slot.PeriodNumber = request.PeriodNumber;
        slot.StartTime = request.StartTime;
        slot.EndTime = request.EndTime;
        slot.Room = request.Room?.Trim();

        Audit("TIMETABLE_SLOT_UPDATED", nameof(TimetableSlot), slot.Id.ToString(), old, request);
        await NotifySectionStudentsAsync(slot.SectionId, slot.AcademicYearId, "Timetable Changed",
            $"Your {slot.DayOfWeek} Period {slot.PeriodNumber} class has been updated ({slot.StartTime:HH\\:mm}–{slot.EndTime:HH\\:mm}).", ct);
        await db.SaveChangesAsync(ct);

        var loaded = await BaseSlotsQuery(slot.AcademicYearId).FirstAsync(s => s.Id == slot.Id, ct);
        return (await MapWithSubstitutionsAsync([loaded], null, ct))[0];
    }

    public async Task DeleteSlotAsync(Guid id, CancellationToken ct = default)
    {
        var slot = await db.TimetableSlots.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new DomainException("SLOT_NOT_FOUND", "Timetable slot not found.", 404);

        await ClearUpcomingChangesAsync(slot.Id, ct);
        db.TimetableSlots.Remove(slot);
        Audit("TIMETABLE_SLOT_DELETED", nameof(TimetableSlot), id.ToString(), new { slot.DayOfWeek, slot.PeriodNumber }, null);
        await NotifySectionStudentsAsync(slot.SectionId, slot.AcademicYearId, "Timetable Updated",
            $"The {slot.DayOfWeek} Period {slot.PeriodNumber} class has been removed from your timetable.", ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<TimetableSubstitutionDto>> GetSubstitutionsAsync(DateOnly? date = null, Guid? academicYearId = null, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        var q = db.TimetableSubstitutions.AsNoTracking()
            .Where(sub => sub.TimetableSlot.AcademicYearId == yearId && sub.Status != SubstitutionStatus.Cancelled);

        if (date.HasValue) q = q.Where(sub => sub.SubstitutionDate == date.Value);

        return await ProjectChanges(q
                .OrderByDescending(sub => sub.SubstitutionDate)
                .ThenBy(sub => sub.TimetableSlot.StartTime))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<TimetableSubstitutionDto>> GetChangesAsync(
        DateOnly? date = null, DateOnly? from = null, DateOnly? to = null, Guid? academicYearId = null, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        var q = db.TimetableSubstitutions.AsNoTracking()
            .Where(sub => sub.TimetableSlot.AcademicYearId == yearId &&
                          (sub.Status == SubstitutionStatus.Assigned || sub.Status == SubstitutionStatus.Cancelled));

        if (date.HasValue) q = q.Where(sub => sub.SubstitutionDate == date.Value);
        if (from.HasValue) q = q.Where(sub => sub.SubstitutionDate >= from.Value);
        if (to.HasValue) q = q.Where(sub => sub.SubstitutionDate <= to.Value);

        // Upcoming lists read soonest first; the full history reads newest first.
        var ordered = date.HasValue || from.HasValue
            ? q.OrderBy(sub => sub.SubstitutionDate)
                .ThenBy(sub => sub.TimetableSlot.StartTime)
                .ThenBy(sub => sub.TimetableSlot.Section.ClassRoom.SortOrder)
                .ThenBy(sub => sub.TimetableSlot.Section.Name)
            : q.OrderByDescending(sub => sub.SubstitutionDate)
                .ThenBy(sub => sub.TimetableSlot.StartTime);

        return await ProjectChanges(ordered).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FreeTeacherDto>> GetFreeTeachersAsync(
        Guid academicYearId, DateOnly date, TimeOnly startTime, TimeOnly endTime, CancellationToken ct = default)
    {
        var day = date.DayOfWeek;
        var scheduledSlots = await db.TimetableSlots.AsNoTracking()
            .Where(s => s.AcademicYearId == academicYearId && s.DayOfWeek == day)
            // A period cancelled for this date leaves its teacher free.
            .Where(s => !db.TimetableSubstitutions.Any(x =>
                x.TimetableSlotId == s.Id && x.SubstitutionDate == date && x.Status == SubstitutionStatus.Cancelled))
            .Select(s => new { s.TeacherId, s.StartTime, s.EndTime })
            .ToListAsync(ct);

        var busyIds = scheduledSlots
            .Where(s => TimeOverlapHelper.Overlaps(startTime, endTime, s.StartTime, s.EndTime))
            .Select(s => s.TeacherId)
            .ToHashSet();

        var existingSubs = await db.TimetableSubstitutions.AsNoTracking()
            .Include(sub => sub.TimetableSlot)
            .Where(sub => sub.SubstitutionDate == date && sub.SubstituteTeacherId.HasValue && sub.Status == SubstitutionStatus.Assigned)
            .Select(sub => new { TeacherId = sub.SubstituteTeacherId!.Value, sub.TimetableSlot.StartTime, sub.TimetableSlot.EndTime })
            .ToListAsync(ct);

        foreach (var s in existingSubs.Where(x => TimeOverlapHelper.Overlaps(startTime, endTime, x.StartTime, x.EndTime)))
            busyIds.Add(s.TeacherId);

        return await db.Teachers.AsNoTracking()
            .Where(t => t.IsActive && !busyIds.Contains(t.Id))
            .OrderBy(t => t.FullName)
            .Select(t => new FreeTeacherDto(t.Id, t.EmployeeCode, t.FullName))
            .ToListAsync(ct);
    }

    public async Task<TimetableSubstitutionDto> CreateSubstitutionAsync(CreateSubstitutionRequest request, CancellationToken ct = default)
    {
        var slot = await BaseSlotsQuery(null).FirstOrDefaultAsync(s => s.Id == request.TimetableSlotId, ct)
            ?? throw new DomainException("SLOT_NOT_FOUND", "Timetable slot not found.", 404);

        if (request.SubstitutionDate.DayOfWeek != slot.DayOfWeek)
            throw new DomainException("SUBSTITUTION_DAY_MISMATCH", $"Selected date falls on {request.SubstitutionDate.DayOfWeek}, but this slot is scheduled on {slot.DayOfWeek}.", 400);

        if (request.SubstituteTeacherId == slot.TeacherId)
            throw new DomainException("SUBSTITUTION_SAME_TEACHER", "Choose a different teacher than the regularly assigned teacher.", 400);

        var subTeacher = await db.Teachers.FirstOrDefaultAsync(t => t.Id == request.SubstituteTeacherId && t.IsActive, ct)
            ?? throw new DomainException("TEACHER_NOT_FOUND", "Substitute teacher not found or inactive.", 404);

        var freeTeachers = await GetFreeTeachersAsync(slot.AcademicYearId, request.SubstitutionDate, slot.StartTime, slot.EndTime, ct);
        if (!freeTeachers.Any(t => t.Id == subTeacher.Id))
            throw new DomainException("SUBSTITUTE_CLASH", $"{subTeacher.FullName} already has a class or substitution during {slot.StartTime:HH\\:mm}–{slot.EndTime:HH\\:mm}.", 409);

        var existing = await db.TimetableSubstitutions
            .Include(s => s.SubstituteTeacher)
            .FirstOrDefaultAsync(s => s.TimetableSlotId == slot.Id && s.SubstitutionDate == request.SubstitutionDate, ct);

        // A substitute for a cancelled period puts the class back on.
        var wasCancelled = existing is { Status: SubstitutionStatus.Cancelled };
        var replacedSubstitute = existing is { Status: SubstitutionStatus.Assigned } && existing.SubstituteTeacherId != subTeacher.Id
            ? existing.SubstituteTeacher
            : null;
        object? before = wasCancelled
            ? new { WasCancelled = true, CancelReason = existing!.Reason }
            : replacedSubstitute is not null ? new { Substitute = replacedSubstitute.FullName } : null;

        if (existing is not null)
        {
            existing.OriginalTeacherId = slot.TeacherId;
            existing.SubstituteTeacherId = subTeacher.Id;
            existing.SubstituteTeacher = subTeacher;
            existing.Reason = request.Reason?.Trim();
            existing.Status = SubstitutionStatus.Assigned;
            existing.AssignedByUserId = currentUser.UserId;
        }
        else
        {
            existing = new TimetableSubstitution
            {
                TimetableSlotId = slot.Id,
                SubstitutionDate = request.SubstitutionDate,
                OriginalTeacherId = slot.TeacherId,
                SubstituteTeacherId = subTeacher.Id,
                Reason = request.Reason?.Trim(),
                Status = SubstitutionStatus.Assigned,
                AssignedByUserId = currentUser.UserId
            };
            db.TimetableSubstitutions.Add(existing);
        }

        // The key must be unique per message: the same record can be reassigned to the same teacher later.
        await notificationSender.SendAsync(subTeacher.UserId, NotificationChannel.Push, "Substitution Assigned",
            $"You are covering {slot.Section.ClassRoom.Name} {slot.Section.Name} ({slot.Subject.Name}) on {request.SubstitutionDate:yyyy-MM-dd} {slot.StartTime:HH\\:mm}–{slot.EndTime:HH\\:mm}.",
            dedupKey: $"sub:{existing.Id}:{subTeacher.Id}:{Guid.NewGuid():N}", ct: ct);

        if (request.SubstitutionDate >= Today && (replacedSubstitute is not null || wasCancelled))
        {
            var notices = new ChangeNotices(notificationSender, currentUser.UserId, "sub", existing.Id);
            notices.MarkSent(subTeacher.UserId);
            var (subject, cls, when) = (slot.Subject.Name, ClassLabel(slot), When(slot, request.SubstitutionDate));

            if (replacedSubstitute is not null)
                await notices.SendAsync(replacedSubstitute.UserId, "Substitution removed",
                    $"You no longer need to cover {subject} for {cls} on {when}. Another teacher will take it.", ct);

            if (wasCancelled)
            {
                await notices.SendAsync(slot.Teacher.UserId, "Class back on",
                    $"Your {subject} class with {cls} on {when} is no longer cancelled. {subTeacher.FullName} will take it.", ct);
                await NotifyFamiliesAsync(notices, slot, "Class back on",
                    $"Your {subject} class on {when} is no longer cancelled. {subTeacher.FullName} will take it.",
                    $"{subject} class for {cls} on {when} is no longer cancelled. {subTeacher.FullName} will take it.", ct);
            }
        }

        Audit("TIMETABLE_SUBSTITUTION_ASSIGNED", nameof(TimetableSubstitution), existing.Id.ToString(), before,
            new { slot.Id, request.SubstitutionDate, Substitute = subTeacher.FullName });
        await db.SaveChangesAsync(ct);

        return await GetChangeAsync(existing.Id, ct);
    }

    public async Task DeleteSubstitutionAsync(Guid id, CancellationToken ct = default)
    {
        var sub = await db.TimetableSubstitutions
            .Include(x => x.SubstituteTeacher)
            .FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainException("SUBSTITUTION_NOT_FOUND", "Substitution not found.", 404);
        if (sub.Status == SubstitutionStatus.Cancelled)
            throw new DomainException("PERIOD_IS_CANCELLED", "This period is cancelled, not covered by a substitute. Restore the period instead.", 400);

        var slot = await BaseSlotsQuery(null).FirstOrDefaultAsync(s => s.Id == sub.TimetableSlotId, ct);
        db.TimetableSubstitutions.Remove(sub);
        Audit("TIMETABLE_SUBSTITUTION_REMOVED", nameof(TimetableSubstitution), id.ToString(),
            new { sub.TimetableSlotId, Date = sub.SubstitutionDate, Substitute = sub.SubstituteTeacher?.FullName }, null);

        if (slot is not null && sub.SubstituteTeacher is not null && sub.SubstitutionDate >= Today)
        {
            var notices = new ChangeNotices(notificationSender, currentUser.UserId, "sub-off", sub.Id);
            await notices.SendAsync(sub.SubstituteTeacher.UserId, "Substitution removed",
                $"You no longer need to cover {slot.Subject.Name} for {ClassLabel(slot)} on {When(slot, sub.SubstitutionDate)}.", ct);
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<TimetableSubstitutionDto> CancelPeriodAsync(CancelPeriodRequest request, CancellationToken ct = default)
    {
        var slot = await BaseSlotsQuery(null).FirstOrDefaultAsync(s => s.Id == request.TimetableSlotId, ct)
            ?? throw new DomainException("SLOT_NOT_FOUND", "Timetable slot not found.", 404);
        var date = request.Date;

        if (date.DayOfWeek != slot.DayOfWeek)
            throw new DomainException("PERIOD_DAY_MISMATCH",
                $"{FormatDate(date)} is a {date.DayOfWeek}, but this period is on {slot.DayOfWeek}s.", 400);
        if (date < Today)
            throw new DomainException("PERIOD_DATE_PASSED", "This date has already passed. You can cancel periods for today or later.", 400);

        var year = await db.AcademicYears.AsNoTracking()
            .Where(y => y.Id == slot.AcademicYearId)
            .Select(y => new { y.Name, y.StartDate, y.EndDate })
            .FirstOrDefaultAsync(ct);
        if (year is not null && (date < year.StartDate || date > year.EndDate))
            throw new DomainException("PERIOD_OUTSIDE_YEAR", $"{FormatDate(date)} is outside the {year.Name} academic year.", 400);

        var record = await db.TimetableSubstitutions
            .Include(x => x.SubstituteTeacher)
            .FirstOrDefaultAsync(x => x.TimetableSlotId == slot.Id && x.SubstitutionDate == date, ct);
        if (record is { Status: SubstitutionStatus.Cancelled })
            throw new DomainException("PERIOD_ALREADY_CANCELLED", "This period is already cancelled for that date.", 409);

        if (await IsPeriodAttendanceTakenAsync(slot, date, ct))
            throw new DomainException("PERIOD_ATTENDANCE_TAKEN", "Attendance has already been taken for this period, so it can't be cancelled.", 409);

        var reason = request.Reason.Trim();
        var replacedSubstitute = record is { Status: SubstitutionStatus.Assigned } ? record.SubstituteTeacher : null;

        if (record is null)
        {
            record = new TimetableSubstitution { TimetableSlotId = slot.Id, SubstitutionDate = date };
            db.TimetableSubstitutions.Add(record);
        }
        record.OriginalTeacherId = slot.TeacherId;
        record.SubstituteTeacherId = null;
        record.SubstituteTeacher = null;
        record.Reason = reason;
        record.Status = SubstitutionStatus.Cancelled;
        record.AssignedByUserId = currentUser.UserId;

        var notices = new ChangeNotices(notificationSender, currentUser.UserId, "cancel", record.Id);
        var (subject, cls, when) = (slot.Subject.Name, ClassLabel(slot), When(slot, date));

        // Teachers always hear about changes to their own day.
        await notices.SendAsync(slot.Teacher.UserId, "Class cancelled",
            $"Your {subject} class with {cls} on {when} has been cancelled. Reason: {reason}", ct);
        if (replacedSubstitute is not null)
            await notices.SendAsync(replacedSubstitute.UserId, "Substitution removed",
                $"You no longer need to cover {subject} for {cls} on {when}. The class has been cancelled.", ct);
        if (request.NotifyStudentsAndParents)
            await NotifyFamiliesAsync(notices, slot, "Class cancelled",
                $"Your {subject} class on {when} has been cancelled. Reason: {reason}",
                $"{subject} class for {cls} on {when} has been cancelled. Reason: {reason}", ct);

        Audit("TIMETABLE_PERIOD_CANCELLED", nameof(TimetableSubstitution), record.Id.ToString(),
            replacedSubstitute is null ? null : new { Substitute = replacedSubstitute.FullName },
            new { TimetableSlotId = slot.Id, Date = date, Reason = reason, request.NotifyStudentsAndParents });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another admin changed the same period at the same moment (one change per period per date).
            throw new DomainException("PERIOD_CHANGED_MEANWHILE", "Someone else changed this period at the same time. Refresh and try again.", 409);
        }

        return await GetChangeAsync(record.Id, ct);
    }

    public async Task RestorePeriodAsync(Guid id, bool notifyStudentsAndParents = true, CancellationToken ct = default)
    {
        var record = await db.TimetableSubstitutions.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainException("CANCELLATION_NOT_FOUND", "This cancelled period was not found. It may have been restored already.", 404);
        if (record.Status != SubstitutionStatus.Cancelled)
            throw new DomainException("PERIOD_NOT_CANCELLED", "This period isn't cancelled.", 400);

        var slot = await BaseSlotsQuery(null).FirstOrDefaultAsync(s => s.Id == record.TimetableSlotId, ct);
        db.TimetableSubstitutions.Remove(record);
        Audit("TIMETABLE_PERIOD_RESTORED", nameof(TimetableSubstitution), id.ToString(),
            new { record.TimetableSlotId, Date = record.SubstitutionDate, record.Reason },
            new { NotifyStudentsAndParents = notifyStudentsAndParents });

        // Nobody needs a message about a date that has already gone.
        if (slot is not null && record.SubstitutionDate >= Today)
        {
            var notices = new ChangeNotices(notificationSender, currentUser.UserId, "restore", record.Id);
            var (subject, cls, when) = (slot.Subject.Name, ClassLabel(slot), When(slot, record.SubstitutionDate));
            await notices.SendAsync(slot.Teacher.UserId, "Class back on",
                $"Your {subject} class with {cls} on {when} is no longer cancelled. It will take place as usual.", ct);
            if (notifyStudentsAndParents)
                await NotifyFamiliesAsync(notices, slot, "Class back on",
                    $"Your {subject} class on {when} is no longer cancelled. It will take place as usual.",
                    $"{subject} class for {cls} on {when} is no longer cancelled. It will take place as usual.", ct);
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Period-wise attendance is saved per subject (not per period), so attendance taken for the subject
    /// that day belongs to this period unless another period of the same subject still runs that day.
    /// </summary>
    private async Task<bool> IsPeriodAttendanceTakenAsync(TimetableSlot slot, DateOnly date, CancellationToken ct)
    {
        var sessionSlotIds = await db.AttendanceSessions.AsNoTracking()
            .Where(s => s.AcademicYearId == slot.AcademicYearId && s.SectionId == slot.SectionId &&
                        s.AttendanceDate == date && s.Mode == AttendanceMode.PeriodWise &&
                        (s.TimetableSlotId == slot.Id || (s.TimetableSlotId == null && s.SubjectId == slot.SubjectId)))
            .Select(s => s.TimetableSlotId)
            .ToListAsync(ct);
        if (sessionSlotIds.Count == 0) return false;
        if (sessionSlotIds.Any(sid => sid == slot.Id)) return true;

        var anotherPeriodStillOn = await db.TimetableSlots.AsNoTracking()
            .AnyAsync(s => s.Id != slot.Id && s.AcademicYearId == slot.AcademicYearId && s.SectionId == slot.SectionId &&
                           s.SubjectId == slot.SubjectId && s.DayOfWeek == slot.DayOfWeek &&
                           !db.TimetableSubstitutions.Any(x =>
                               x.TimetableSlotId == s.Id && x.SubstitutionDate == date && x.Status == SubstitutionStatus.Cancelled), ct);
        return !anotherPeriodStillOn;
    }

    /// <summary>
    /// Drops substitutes and cancellations planned for today or later on a period whose day or class is
    /// changing, or which is being removed: they no longer match the timetable. Substitute teachers are told.
    /// Call before the period itself is changed (names and times are read from the saved timetable).
    /// </summary>
    private async Task ClearUpcomingChangesAsync(Guid slotId, CancellationToken ct)
    {
        var today = Today;
        var upcoming = await db.TimetableSubstitutions
            .Include(x => x.SubstituteTeacher)
            .Where(x => x.TimetableSlotId == slotId && x.SubstitutionDate >= today)
            .ToListAsync(ct);
        if (upcoming.Count == 0) return;

        var slot = await BaseSlotsQuery(null).FirstOrDefaultAsync(s => s.Id == slotId, ct);
        if (slot is not null)
        {
            foreach (var change in upcoming.Where(c => c.Status == SubstitutionStatus.Assigned && c.SubstituteTeacher is not null))
            {
                var notices = new ChangeNotices(notificationSender, currentUser.UserId, "sub-off", change.Id);
                await notices.SendAsync(change.SubstituteTeacher!.UserId, "Substitution removed",
                    $"You no longer need to cover {slot.Subject.Name} for {ClassLabel(slot)} on {When(slot, change.SubstitutionDate)}. The timetable has changed.", ct);
            }
        }

        db.TimetableSubstitutions.RemoveRange(upcoming);
        Audit("TIMETABLE_UPCOMING_CHANGES_CLEARED", nameof(TimetableSlot), slotId.ToString(),
            upcoming.Select(c => new { Date = c.SubstitutionDate, Status = c.Status.ToString() }).ToList(), null);
    }

    private async Task ValidateNoClashesAsync(SaveTimetableSlotRequest req, Guid? excludeSlotId, CancellationToken ct)
    {
        var sameDay = await db.TimetableSlots.AsNoTracking()
            .Include(s => s.Section).ThenInclude(sec => sec.ClassRoom)
            .Include(s => s.Teacher)
            .Where(s => s.AcademicYearId == req.AcademicYearId && s.DayOfWeek == req.DayOfWeek && (excludeSlotId == null || s.Id != excludeSlotId.Value))
            .ToListAsync(ct);

        foreach (var existing in sameDay)
        {
            if (existing.SectionId == req.SectionId && existing.PeriodNumber == req.PeriodNumber)
                throw new DomainException("SECTION_PERIOD_CLASH",
                    $"Period {req.PeriodNumber} is already scheduled for {existing.Section.ClassRoom.Name} {existing.Section.Name} on {req.DayOfWeek}.", 409);

            if (!TimeOverlapHelper.Overlaps(req.StartTime, req.EndTime, existing.StartTime, existing.EndTime))
                continue;

            if (existing.SectionId == req.SectionId)
                throw new DomainException("SECTION_TIME_CLASH",
                    $"{existing.Section.ClassRoom.Name} {existing.Section.Name} already has a class from {existing.StartTime:HH\\:mm} to {existing.EndTime:HH\\:mm}.", 409);

            if (existing.TeacherId == req.TeacherId)
                throw new DomainException("TEACHER_CLASH",
                    $"Clash detected: {existing.Teacher.FullName} is already teaching {existing.Section.ClassRoom.Name} {existing.Section.Name} ({existing.StartTime:HH\\:mm}–{existing.EndTime:HH\\:mm}).", 409);

            if (!string.IsNullOrWhiteSpace(req.Room) &&
                !string.IsNullOrWhiteSpace(existing.Room) &&
                existing.Room.Equals(req.Room.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new DomainException("ROOM_CLASH",
                    $"Room '{existing.Room}' is already booked for {existing.Section.ClassRoom.Name} {existing.Section.Name} ({existing.StartTime:HH\\:mm}–{existing.EndTime:HH\\:mm}).", 409);
        }
    }

    private IQueryable<TimetableSlot> BaseSlotsQuery(Guid? yearId)
    {
        var q = db.TimetableSlots.AsNoTracking()
            .Include(s => s.Section).ThenInclude(sec => sec.ClassRoom)
            .Include(s => s.Subject)
            .Include(s => s.Teacher)
            .AsQueryable();
        if (yearId.HasValue) q = q.Where(s => s.AcademicYearId == yearId.Value);
        return q;
    }

    private async Task<List<TimetableSlotDto>> MapWithSubstitutionsAsync(List<TimetableSlot> slots, DateOnly? date, CancellationToken ct)
    {
        // With a date, each period is matched to its next occurrence on or after that date (the coming 7 days),
        // so a weekly view shows upcoming substitutes and cancellations on the right day.
        Dictionary<(Guid SlotId, DateOnly Date), TimetableSubstitution> changes = [];
        if (date.HasValue && slots.Count > 0)
        {
            var from = date.Value;
            var to = from.AddDays(6);
            var slotIds = slots.Select(s => s.Id).ToList();
            var rows = await db.TimetableSubstitutions.AsNoTracking()
                .Include(x => x.SubstituteTeacher)
                .Where(x => slotIds.Contains(x.TimetableSlotId) && x.SubstitutionDate >= from && x.SubstitutionDate <= to &&
                            (x.Status == SubstitutionStatus.Assigned || x.Status == SubstitutionStatus.Cancelled))
                .ToListAsync(ct);
            changes = rows.ToDictionary(x => (x.TimetableSlotId, x.SubstitutionDate));
        }

        return slots.Select(s =>
        {
            DateOnly? occursOn = date.HasValue ? PeriodCancellations.NextOccurrence(date.Value, s.DayOfWeek) : null;
            TimetableSubstitution? change = null;
            if (occursOn.HasValue) changes.TryGetValue((s.Id, occursOn.Value), out change);
            var sub = change is { Status: SubstitutionStatus.Assigned } ? change : null;
            var cancelled = change is { Status: SubstitutionStatus.Cancelled } ? change : null;
            return new TimetableSlotDto(
                s.Id, s.AcademicYearId, s.SectionId, s.Section.ClassRoom.Name, s.Section.Name,
                s.SubjectId, s.Subject.Code, s.Subject.Name,
                s.TeacherId, s.Teacher.FullName,
                s.DayOfWeek, s.PeriodNumber, s.StartTime, s.EndTime, s.Room,
                sub?.SubstituteTeacherId, sub?.SubstituteTeacher?.FullName, sub is not null,
                cancelled is not null, cancelled?.Reason, occursOn);
        }).ToList();
    }

    private Task<TimetableSubstitutionDto> GetChangeAsync(Guid id, CancellationToken ct) =>
        ProjectChanges(db.TimetableSubstitutions.AsNoTracking().Where(x => x.Id == id)).FirstAsync(ct);

    private static IQueryable<TimetableSubstitutionDto> ProjectChanges(IQueryable<TimetableSubstitution> q) =>
        q.Select(sub => new TimetableSubstitutionDto(
            sub.Id, sub.TimetableSlotId, sub.SubstitutionDate,
            sub.TimetableSlot.DayOfWeek, sub.TimetableSlot.PeriodNumber,
            sub.TimetableSlot.StartTime, sub.TimetableSlot.EndTime,
            sub.TimetableSlot.Section.ClassRoom.Name, sub.TimetableSlot.Section.Name,
            sub.TimetableSlot.Subject.Name,
            sub.OriginalTeacherId, sub.OriginalTeacher.FullName,
            sub.SubstituteTeacherId, sub.SubstituteTeacher != null ? sub.SubstituteTeacher.FullName : null,
            sub.Reason, sub.Status,
            sub.AssignedByUser != null ? sub.AssignedByUser.FullName : null,
            sub.UpdatedAtUtc));

    /// <summary>Tells the class's active students and every parent linked to them (one message per person).</summary>
    private async Task NotifyFamiliesAsync(ChangeNotices notices, TimetableSlot slot, string title, string studentBody, string parentBody, CancellationToken ct)
    {
        var students = await db.StudentEnrollments.AsNoTracking()
            .Where(e => e.SectionId == slot.SectionId && e.AcademicYearId == slot.AcademicYearId &&
                        e.Status == EnrollmentStatus.Active && e.Student.IsActive)
            .Select(e => new { e.StudentId, e.Student.UserId })
            .ToListAsync(ct);
        if (students.Count == 0) return;

        var studentIds = students.Select(s => s.StudentId).Distinct().ToList();
        var parentUserIds = await db.ParentStudents.AsNoTracking()
            .Where(ps => studentIds.Contains(ps.StudentId))
            .Select(ps => ps.Parent.UserId)
            .Distinct()
            .ToListAsync(ct);

        foreach (var s in students) await notices.SendAsync(s.UserId, title, studentBody, ct);
        foreach (var uid in parentUserIds) await notices.SendAsync(uid, title, parentBody, ct);
    }

    private async Task NotifySectionStudentsAsync(Guid sectionId, Guid academicYearId, string title, string body, CancellationToken ct)
    {
        var studentUserIds = await db.StudentEnrollments.AsNoTracking()
            .Where(e => e.SectionId == sectionId && e.AcademicYearId == academicYearId && e.Status == EnrollmentStatus.Active)
            .Select(e => e.Student.UserId)
            .Distinct()
            .ToListAsync(ct);

        foreach (var uid in studentUserIds)
            await notificationSender.SendAsync(uid, NotificationChannel.Push, title, body, ct: ct);
    }

    private static string ClassLabel(TimetableSlot s) => $"{s.Section.ClassRoom.Name} {s.Section.Name}";

    /// <summary>e.g. "Friday, 26 Dec, 08:30–09:15".</summary>
    private static string When(TimetableSlot s, DateOnly date) =>
        $"{date.ToString("dddd, d MMM", CultureInfo.InvariantCulture)}, {s.StartTime:HH\\:mm}–{s.EndTime:HH\\:mm}";

    private static string FormatDate(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    private async Task<Guid> ResolveYearIdAsync(Guid? yearId, CancellationToken ct) =>
        yearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => y.Id).FirstAsync(ct);

    private void Audit(string action, string entityType, string entityId, object? oldVal, object? newVal)
    {
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = currentUser.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OldValuesJson = oldVal is null ? null : JsonSerializer.Serialize(oldVal),
            NewValuesJson = newVal is null ? null : JsonSerializer.Serialize(newVal),
            IpAddress = currentUser.IpAddress,
            CorrelationId = currentUser.CorrelationId,
            OccurredAtUtc = clock.UtcNow
        });
    }

    /// <summary>
    /// The push messages for one timetable change: each person gets at most one, and the admin making the
    /// change gets none. Keys stay unique because the same record can change several times.
    /// </summary>
    private sealed class ChangeNotices(INotificationSender sender, Guid? actorUserId, string kind, Guid changeId)
    {
        private readonly HashSet<Guid> _sent = [];
        private readonly string _eventId = Guid.NewGuid().ToString("N");

        public void MarkSent(Guid userId) => _sent.Add(userId);

        public async Task SendAsync(Guid userId, string title, string body, CancellationToken ct)
        {
            if (userId == Guid.Empty || userId == actorUserId || !_sent.Add(userId)) return;
            await sender.SendAsync(userId, NotificationChannel.Push, title, body,
                dedupKey: $"tt:{kind}:{changeId:N}:{userId:N}:{_eventId}", ct: ct);
        }
    }
}
