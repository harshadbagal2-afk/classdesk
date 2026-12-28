using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClassDesk.Application.Common.Helpers;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Features.Timetable;
using ClassDesk.Domain.Entities.Operations;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Attendance;

public sealed record AttendanceStudentRowDto(
    Guid StudentId,
    string FullName,
    string AdmissionNumber,
    string RollNumber,
    AttendanceStatus Status,
    string? Remarks,
    bool MarkedViaLeave);

public sealed record AttendanceSessionDetailDto(
    Guid? SessionId,
    Guid AcademicYearId,
    Guid SectionId,
    string ClassRoomName,
    string SectionName,
    AttendanceMode Mode,
    DateOnly AttendanceDate,
    Guid? SubjectId,
    string? SubjectName,
    Guid? TimetableSlotId,
    bool IsLockedForTeacher,
    DateTime? LockedAtUtc,
    DateTime? QrExpiresAtUtc,
    IReadOnlyList<AttendanceStudentRowDto> Students,
    // Period-wise only: an admin cancelled the class for this date, so attendance can't be saved.
    bool IsCancelled = false,
    string? CancelReason = null);

public sealed record MarkAttendanceItem(Guid StudentId, AttendanceStatus Status, string? Remarks = null);

public sealed record SaveAttendanceSessionRequest(
    Guid AcademicYearId,
    Guid SectionId,
    AttendanceMode Mode,
    DateOnly AttendanceDate,
    Guid? SubjectId,
    Guid? TimetableSlotId,
    IReadOnlyList<MarkAttendanceItem> Records);

public sealed record QrCodeResponse(Guid SessionId, string QrToken, DateTime ExpiresAtUtc, int ValidSeconds);
public sealed record QrCheckInRequest(Guid SessionId, string QrToken);
public sealed record QrCheckInResult(Guid SessionId, Guid StudentId, string StudentName, AttendanceStatus Status, DateTime MarkedAtUtc);

public sealed record AttendanceCalendarEntryDto(DateOnly Date, AttendanceStatus Status, string? SubjectName, AttendanceMode Mode);
public sealed record SubjectAttendanceDto(Guid SubjectId, string SubjectName, int Present, int Late, int Absent, int Leave, int Total, decimal Percentage);

public sealed record StudentAttendanceSummaryDto(
    Guid StudentId,
    string StudentName,
    int PresentCount,
    int LateCount,
    int AbsentCount,
    int LeaveCount,
    int TotalCount,
    decimal Percentage,
    bool IsLowAttendance,
    decimal ThresholdPercent,
    IReadOnlyList<AttendanceCalendarEntryDto> Calendar,
    IReadOnlyList<SubjectAttendanceDto> SubjectBreakdown);

public sealed record LowAttendanceStudentDto(
    Guid StudentId,
    string FullName,
    string AdmissionNumber,
    string ClassRoomName,
    string SectionName,
    int PresentCount,
    int LateCount,
    int AbsentCount,
    int TotalCount,
    decimal Percentage);

public sealed record SectionDailyTrendDto(DateOnly Date, int Present, int Late, int Absent, int Leave, decimal Percentage);

public sealed class SaveAttendanceSessionValidator : AbstractValidator<SaveAttendanceSessionRequest>
{
    public SaveAttendanceSessionValidator()
    {
        RuleFor(x => x.AcademicYearId).NotEmpty();
        RuleFor(x => x.SectionId).NotEmpty();
        RuleFor(x => x.Records).NotEmpty().WithMessage("Provide at least one student attendance entry.");
    }
}

public sealed class QrCheckInValidator : AbstractValidator<QrCheckInRequest>
{
    public QrCheckInValidator()
    {
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.QrToken).NotEmpty();
    }
}

public static class AttendanceCalculator
{
    /// <summary>Present + Late count as attended over all marked entries (rounded to 1 decimal).</summary>
    public static decimal ComputePercentage(int present, int late, int total)
    {
        if (total <= 0) return 0m;
        return Math.Round(((present + late) * 100m) / total, 1, MidpointRounding.AwayFromZero);
    }

    public static bool IsLow(decimal percentage, decimal thresholdPercent, int total) =>
        total > 0 && percentage < thresholdPercent;
}

public interface IAttendanceService
{
    Task<AttendanceSessionDetailDto> GetSessionAsync(
        Guid sectionId, DateOnly date, AttendanceMode mode, Guid? subjectId = null, Guid? timetableSlotId = null, Guid? academicYearId = null, CancellationToken ct = default);
    Task<AttendanceSessionDetailDto> SaveSessionAsync(SaveAttendanceSessionRequest request, CancellationToken ct = default);
    Task<QrCodeResponse> GenerateQrAsync(Guid sessionId, CancellationToken ct = default);
    Task<QrCheckInResult> CheckInByQrAsync(QrCheckInRequest request, CancellationToken ct = default);
    Task<StudentAttendanceSummaryDto> GetStudentSummaryAsync(Guid studentId, Guid? academicYearId = null, int? month = null, int? year = null, CancellationToken ct = default);
    Task<StudentAttendanceSummaryDto> GetMySummaryAsync(Guid? academicYearId = null, int? month = null, int? year = null, CancellationToken ct = default);
    Task<IReadOnlyList<LowAttendanceStudentDto>> GetLowAttendanceAsync(Guid? academicYearId = null, decimal? thresholdPercent = null, CancellationToken ct = default);
    Task<IReadOnlyList<SectionDailyTrendDto>> GetSectionTrendAsync(Guid sectionId, DateOnly from, DateOnly to, Guid? academicYearId = null, CancellationToken ct = default);
}

public sealed class AttendanceService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    INotificationSender notificationSender,
    IRealtimeNotifier realtime) : IAttendanceService
{
    public async Task<AttendanceSessionDetailDto> GetSessionAsync(
        Guid sectionId, DateOnly date, AttendanceMode mode, Guid? subjectId = null, Guid? timetableSlotId = null, Guid? academicYearId = null, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
            if (!scope.CanAccessSection(sectionId))
                throw new DomainException("SECTION_ACCESS_DENIED", "You can only view attendance for your assigned sections.", 403);
        }
        var section = await db.Sections.AsNoTracking().Include(s => s.ClassRoom).FirstOrDefaultAsync(s => s.Id == sectionId, ct)
            ?? throw new DomainException("SECTION_NOT_FOUND", "Section not found.", 404);

        var subjectName = subjectId.HasValue
            ? await db.Subjects.Where(s => s.Id == subjectId.Value).Select(s => s.Name).FirstOrDefaultAsync(ct)
            : null;

        var session = await FindSessionAsync(yearId, sectionId, date, mode, subjectId, timetableSlotId, ct);
        var enrollments = await db.StudentEnrollments.AsNoTracking()
            .Include(e => e.Student)
            .Where(e => e.AcademicYearId == yearId && e.SectionId == sectionId && e.Status == EnrollmentStatus.Active && e.Student.IsActive)
            .OrderBy(e => e.RollNumber)
            .ToListAsync(ct);

        var existingRecords = session is null
            ? new Dictionary<Guid, AttendanceRecord>()
            : await db.AttendanceRecords.AsNoTracking()
                .Where(r => r.SessionId == session.Id)
                .ToDictionaryAsync(r => r.StudentId, ct);

        var editWindowHours = await GetDecimalSettingAsync("attendance.teacherEditWindowHours", 24m, ct);
        var isLocked = session is not null && (clock.UtcNow - session.CreatedAtUtc).TotalHours > (double)editWindowHours;
        var (isCancelled, cancelReason) = mode == AttendanceMode.PeriodWise
            ? await PeriodCancellations.GetAttendanceBlockAsync(db, yearId, sectionId, subjectId, timetableSlotId, date, ct)
            : (false, null);

        var rows = enrollments.Select(e =>
        {
            existingRecords.TryGetValue(e.StudentId, out var rec);
            return new AttendanceStudentRowDto(
                e.StudentId,
                e.Student.FullName,
                e.Student.AdmissionNumber,
                e.RollNumber,
                rec?.Status ?? AttendanceStatus.Present,
                rec?.Remarks,
                rec?.MarkedViaLeaveId.HasValue == true);
        }).ToList();

        return new AttendanceSessionDetailDto(
            session?.Id, yearId, section.Id, section.ClassRoom.Name, section.Name,
            mode, date, subjectId, subjectName, timetableSlotId,
            isLocked, session?.LockedAtUtc, session?.QrExpiresAtUtc, rows,
            isCancelled, cancelReason);
    }

    public async Task<AttendanceSessionDetailDto> SaveSessionAsync(SaveAttendanceSessionRequest request, CancellationToken ct = default)
    {
        await ValidateModeAllowedAsync(request.Mode, ct);
        if (request.Mode == AttendanceMode.PeriodWise && !request.SubjectId.HasValue)
            throw new DomainException("SUBJECT_REQUIRED", "Select a subject for period-wise attendance.", 400);

        var isAdmin = currentUser.IsInRole(RoleCodes.Admin) || currentUser.IsInRole(RoleCodes.SuperAdmin);
        var teacherId = await EnsureCanMarkSectionAsync(request.AcademicYearId, request.SectionId, isAdmin, ct);

        if (request.Mode == AttendanceMode.PeriodWise)
        {
            var (isCancelled, _) = await PeriodCancellations.GetAttendanceBlockAsync(
                db, request.AcademicYearId, request.SectionId, request.SubjectId, request.TimetableSlotId, request.AttendanceDate, ct);
            if (isCancelled)
                throw new DomainException("PERIOD_CANCELLED", "This class is cancelled for that date, so attendance can't be taken for it.", 409);
        }

        var session = await FindSessionAsync(request.AcademicYearId, request.SectionId, request.AttendanceDate, request.Mode, request.SubjectId, request.TimetableSlotId, ct);
        var editWindowHours = await GetDecimalSettingAsync("attendance.teacherEditWindowHours", 24m, ct);
        var now = clock.UtcNow;

        if (session is not null && !isAdmin && (now - session.CreatedAtUtc).TotalHours > (double)editWindowHours)
            throw new DomainException("ATTENDANCE_LOCKED", $"Attendance can only be edited by teachers within {editWindowHours} hours. Ask an admin to update it.", 403);

        if (session is null)
        {
            session = new AttendanceSession
            {
                AcademicYearId = request.AcademicYearId,
                SectionId = request.SectionId,
                SubjectId = request.Mode == AttendanceMode.PeriodWise ? request.SubjectId : null,
                TimetableSlotId = request.TimetableSlotId,
                MarkedByTeacherId = teacherId,
                Mode = request.Mode,
                AttendanceDate = request.AttendanceDate,
                LockedAtUtc = now.AddHours((double)editWindowHours)
            };
            db.AttendanceSessions.Add(session);
        }

        var existingRecords = await db.AttendanceRecords
            .Where(r => r.SessionId == session.Id)
            .ToDictionaryAsync(r => r.StudentId, ct);

        foreach (var item in request.Records)
        {
            if (existingRecords.TryGetValue(item.StudentId, out var rec))
            {
                rec.Status = item.Status;
                rec.Remarks = item.Remarks?.Trim();
            }
            else
            {
                db.AttendanceRecords.Add(new AttendanceRecord
                {
                    SessionId = session.Id,
                    StudentId = item.StudentId,
                    Status = item.Status,
                    Remarks = item.Remarks?.Trim()
                });
            }
        }

        Audit("ATTENDANCE_SAVED", nameof(AttendanceSession), session.Id.ToString(), null,
            new { request.SectionId, request.AttendanceDate, request.Mode, count = request.Records.Count });
        await db.SaveChangesAsync(ct);

        // Check low-attendance alerts for students marked Absent
        var threshold = await GetDecimalSettingAsync("attendance.lowThresholdPercent", 75m, ct);
        var absentIds = request.Records.Where(r => r.Status == AttendanceStatus.Absent).Select(r => r.StudentId).Distinct().ToList();
        if (absentIds.Count > 0)
        {
            await SendLowAttendanceAlertsAsync(absentIds, request.AcademicYearId, request.AttendanceDate, threshold, ct);
            await db.SaveChangesAsync(ct);
        }

        return await GetSessionAsync(request.SectionId, request.AttendanceDate, request.Mode, request.SubjectId, request.TimetableSlotId, request.AcademicYearId, ct);
    }

    public async Task<QrCodeResponse> GenerateQrAsync(Guid sessionId, CancellationToken ct = default)
    {
        var session = await db.AttendanceSessions.FirstOrDefaultAsync(s => s.Id == sessionId, ct)
            ?? throw new DomainException("SESSION_NOT_FOUND", "Save the attendance session first before generating a QR code.", 404);

        var isAdmin = currentUser.IsInRole(RoleCodes.Admin) || currentUser.IsInRole(RoleCodes.SuperAdmin);
        await EnsureCanMarkSectionAsync(session.AcademicYearId, session.SectionId, isAdmin, ct);

        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        var expiresAt = clock.UtcNow.AddSeconds(60);
        session.QrTokenHash = HashToken(rawToken);
        session.QrExpiresAtUtc = expiresAt;

        await db.SaveChangesAsync(ct);
        return new QrCodeResponse(session.Id, rawToken, expiresAt, 60);
    }

    public async Task<QrCheckInResult> CheckInByQrAsync(QrCheckInRequest request, CancellationToken ct = default)
    {
        var userId = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var student = await db.Students.FirstOrDefaultAsync(s => s.UserId == userId && s.IsActive, ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Only enrolled students can scan QR attendance.", 403);

        var session = await db.AttendanceSessions.FirstOrDefaultAsync(s => s.Id == request.SessionId, ct)
            ?? throw new DomainException("SESSION_NOT_FOUND", "Attendance QR session not found.", 404);

        var now = clock.UtcNow;
        if (session.QrTokenHash is null || session.QrExpiresAtUtc is null || session.QrExpiresAtUtc <= now)
            throw new DomainException("QR_EXPIRED", "This QR code has expired (valid for 60 seconds). Ask your teacher to refresh it.", 400);

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(session.QrTokenHash),
                Encoding.UTF8.GetBytes(HashToken(request.QrToken))))
            throw new DomainException("QR_INVALID", "Invalid QR code token.", 400);

        var enrolled = await db.StudentEnrollments.AnyAsync(e =>
            e.StudentId == student.Id &&
            e.AcademicYearId == session.AcademicYearId &&
            e.SectionId == session.SectionId &&
            e.Status == EnrollmentStatus.Active, ct);
        if (!enrolled)
            throw new DomainException("STUDENT_WRONG_SECTION", "You are not enrolled in this class section.", 403);

        var record = await db.AttendanceRecords.FirstOrDefaultAsync(r => r.SessionId == session.Id && r.StudentId == student.Id, ct);
        if (record is null)
        {
            record = new AttendanceRecord { SessionId = session.Id, StudentId = student.Id, Status = AttendanceStatus.Present, Remarks = "QR check-in" };
            db.AttendanceRecords.Add(record);
        }
        else
        {
            record.Status = AttendanceStatus.Present;
            record.Remarks = "QR check-in";
        }

        await db.SaveChangesAsync(ct);

        var result = new QrCheckInResult(session.Id, student.Id, student.FullName, AttendanceStatus.Present, now);
        await realtime.BroadcastToGroupAsync($"attendance-session:{session.Id}", "QrAttendanceMarked", result, ct);
        return result;
    }

    public async Task<StudentAttendanceSummaryDto> GetMySummaryAsync(Guid? academicYearId = null, int? month = null, int? year = null, CancellationToken ct = default)
    {
        var userId = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var studentId = await db.Students.Where(s => s.UserId == userId).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student profile not found.", 404);

        return await GetStudentSummaryAsync(studentId, academicYearId, month, year, ct);
    }

    public async Task<StudentAttendanceSummaryDto> GetStudentSummaryAsync(Guid studentId, Guid? academicYearId = null, int? month = null, int? year = null, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == studentId, ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student not found.", 404);

        if (TeacherScopeHelper.IsScopedTeacher(currentUser) && student.UserId != currentUser.UserId &&
            !(currentUser.IsInRole(RoleCodes.Parent) && await db.ParentStudents.AnyAsync(ps => ps.Parent.UserId == currentUser.UserId && ps.StudentId == studentId, ct)))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
            var secList = scope.SectionIds.ToList();
            var allowed = await db.StudentEnrollments.AnyAsync(e => e.StudentId == studentId && e.AcademicYearId == yearId && secList.Contains(e.SectionId), ct);
            if (!allowed)
                throw new DomainException("STUDENT_SCOPE_DENIED", "You can only view attendance for students in your assigned sections.", 403);
        }

        var q = db.AttendanceRecords.AsNoTracking()
            .Include(r => r.Session).ThenInclude(s => s.Subject)
            .Where(r => r.StudentId == studentId && r.Session.AcademicYearId == yearId);

        if (month.HasValue && year.HasValue)
        {
            var start = new DateOnly(year.Value, month.Value, 1);
            var end = start.AddMonths(1).AddDays(-1);
            q = q.Where(r => r.Session.AttendanceDate >= start && r.Session.AttendanceDate <= end);
        }

        var records = await q.OrderByDescending(r => r.Session.AttendanceDate).ToListAsync(ct);

        var present = records.Count(r => r.Status == AttendanceStatus.Present);
        var late = records.Count(r => r.Status == AttendanceStatus.Late);
        var absent = records.Count(r => r.Status == AttendanceStatus.Absent);
        var leave = records.Count(r => r.Status == AttendanceStatus.Leave);
        var total = records.Count;
        var pct = AttendanceCalculator.ComputePercentage(present, late, total);
        var threshold = await GetDecimalSettingAsync("attendance.lowThresholdPercent", 75m, ct);

        var calendar = records.Select(r => new AttendanceCalendarEntryDto(
            r.Session.AttendanceDate, r.Status, r.Session.Subject?.Name, r.Session.Mode)).ToList();

        var subjectBreakdown = records
            .Where(r => r.Session.SubjectId.HasValue && r.Session.Subject is not null)
            .GroupBy(r => new { Id = r.Session.SubjectId!.Value, Name = r.Session.Subject!.Name })
            .Select(g =>
            {
                var sp = g.Count(x => x.Status == AttendanceStatus.Present);
                var sl = g.Count(x => x.Status == AttendanceStatus.Late);
                var sa = g.Count(x => x.Status == AttendanceStatus.Absent);
                var sv = g.Count(x => x.Status == AttendanceStatus.Leave);
                var st = g.Count();
                return new SubjectAttendanceDto(g.Key.Id, g.Key.Name, sp, sl, sa, sv, st, AttendanceCalculator.ComputePercentage(sp, sl, st));
            })
            .OrderBy(x => x.SubjectName)
            .ToList();

        return new StudentAttendanceSummaryDto(
            student.Id, student.FullName, present, late, absent, leave, total,
            pct, AttendanceCalculator.IsLow(pct, threshold, total), threshold,
            calendar, subjectBreakdown);
    }

    public async Task<IReadOnlyList<LowAttendanceStudentDto>> GetLowAttendanceAsync(Guid? academicYearId = null, decimal? thresholdPercent = null, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        var threshold = thresholdPercent ?? await GetDecimalSettingAsync("attendance.lowThresholdPercent", 75m, ct);

        var grouped = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.Session.AcademicYearId == yearId)
            .GroupBy(r => r.StudentId)
            .Select(g => new
            {
                StudentId = g.Key,
                Present = g.Count(x => x.Status == AttendanceStatus.Present),
                Late = g.Count(x => x.Status == AttendanceStatus.Late),
                Absent = g.Count(x => x.Status == AttendanceStatus.Absent),
                Total = g.Count()
            })
            .ToListAsync(ct);

        var lowIds = grouped
            .Where(g => AttendanceCalculator.IsLow(AttendanceCalculator.ComputePercentage(g.Present, g.Late, g.Total), threshold, g.Total))
            .ToDictionary(g => g.StudentId);

        if (lowIds.Count == 0) return [];

        var enrollmentsQuery = db.StudentEnrollments.AsNoTracking()
            .Include(e => e.Student)
            .Include(e => e.ClassRoom)
            .Include(e => e.Section)
            .Where(e => e.AcademicYearId == yearId && lowIds.Keys.Contains(e.StudentId));

        if (TeacherScopeHelper.IsScopedTeacherExcludingAccountant(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
            var secList = scope.SectionIds.ToList();
            enrollmentsQuery = enrollmentsQuery.Where(e => secList.Contains(e.SectionId));
        }

        var enrollments = await enrollmentsQuery.ToListAsync(ct);

        return enrollments
            .Select(e =>
            {
                var g = lowIds[e.StudentId];
                return new LowAttendanceStudentDto(
                    e.StudentId, e.Student.FullName, e.Student.AdmissionNumber,
                    e.ClassRoom.Name, e.Section.Name,
                    g.Present, g.Late, g.Absent, g.Total,
                    AttendanceCalculator.ComputePercentage(g.Present, g.Late, g.Total));
            })
            .OrderBy(x => x.Percentage)
            .ToList();
    }

    public async Task<IReadOnlyList<SectionDailyTrendDto>> GetSectionTrendAsync(
        Guid sectionId, DateOnly from, DateOnly to, Guid? academicYearId = null, CancellationToken ct = default)
    {
        var yearId = await ResolveYearIdAsync(academicYearId, ct);
        if (TeacherScopeHelper.IsScopedTeacherExcludingAccountant(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
            if (!scope.CanAccessSection(sectionId))
                throw new DomainException("SECTION_ACCESS_DENIED", "You can only view attendance trends for your assigned sections.", 403);
        }
        var rows = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.Session.AcademicYearId == yearId && r.Session.SectionId == sectionId && r.Session.AttendanceDate >= from && r.Session.AttendanceDate <= to)
            .GroupBy(r => r.Session.AttendanceDate)
            .Select(g => new
            {
                Date = g.Key,
                Present = g.Count(x => x.Status == AttendanceStatus.Present),
                Late = g.Count(x => x.Status == AttendanceStatus.Late),
                Absent = g.Count(x => x.Status == AttendanceStatus.Absent),
                Leave = g.Count(x => x.Status == AttendanceStatus.Leave),
                Total = g.Count()
            })
            .OrderBy(x => x.Date)
            .ToListAsync(ct);

        return rows.Select(r => new SectionDailyTrendDto(
            r.Date, r.Present, r.Late, r.Absent, r.Leave,
            AttendanceCalculator.ComputePercentage(r.Present, r.Late, r.Total))).ToList();
    }

    private async Task SendLowAttendanceAlertsAsync(List<Guid> studentIds, Guid yearId, DateOnly date, decimal threshold, CancellationToken ct)
    {
        var stats = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.Session.AcademicYearId == yearId && studentIds.Contains(r.StudentId))
            .GroupBy(r => r.StudentId)
            .Select(g => new
            {
                StudentId = g.Key,
                Present = g.Count(x => x.Status == AttendanceStatus.Present),
                Late = g.Count(x => x.Status == AttendanceStatus.Late),
                Total = g.Count()
            })
            .ToListAsync(ct);

        var users = await db.Students.AsNoTracking()
            .Where(s => studentIds.Contains(s.Id))
            .Select(s => new { s.Id, s.UserId, s.FullName })
            .ToDictionaryAsync(x => x.Id, ct);

        foreach (var s in stats)
        {
            var pct = AttendanceCalculator.ComputePercentage(s.Present, s.Late, s.Total);
            if (!AttendanceCalculator.IsLow(pct, threshold, s.Total) || !users.TryGetValue(s.StudentId, out var student))
                continue;

            var dedupKey = $"low-att:{s.StudentId}:{date:yyyyMMdd}";
            if (await db.NotificationLogs.AnyAsync(n => n.DedupKey == dedupKey, ct)) continue;

            await notificationSender.SendAsync(student.UserId, NotificationChannel.Push,
                "Low Attendance Alert",
                $"Your attendance is {pct}%, which is below the required {threshold}%. Please attend classes regularly.",
                dedupKey: dedupKey, ct: ct);
        }
    }

    private async Task<Guid> EnsureCanMarkSectionAsync(Guid yearId, Guid sectionId, bool isAdmin, CancellationToken ct)
    {
        if (isAdmin)
        {
            var userId = currentUser.UserId;
            var ownTeacher = await db.Teachers.Where(t => t.UserId == userId).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
            return ownTeacher ?? await db.Teachers.Select(t => t.Id).FirstAsync(ct);
        }

        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var teacher = await db.Teachers.FirstOrDefaultAsync(t => t.UserId == uid && t.IsActive, ct)
            ?? throw new DomainException("TEACHER_NOT_FOUND", "Active teacher profile required.", 403);

        var isClassTeacher = await db.Sections.AnyAsync(s => s.Id == sectionId && s.ClassTeacherId == teacher.Id, ct);
        var isAssigned = await db.TeacherSubjectAssignments.AnyAsync(a =>
            a.AcademicYearId == yearId && a.SectionId == sectionId && a.TeacherId == teacher.Id, ct);

        if (!isClassTeacher && !isAssigned)
            throw new DomainException("SECTION_ACCESS_DENIED", "You can only mark attendance for your assigned classes/sections.", 403);

        return teacher.Id;
    }

    private async Task ValidateModeAllowedAsync(AttendanceMode requested, CancellationToken ct)
    {
        var raw = await db.Settings.Where(s => s.Key == "attendance.mode").Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        var configured = raw?.Trim('"', ' ').ToUpperInvariant() ?? "BOTH";
        if (configured == "DAILY" && requested == AttendanceMode.PeriodWise)
            throw new DomainException("ATTENDANCE_MODE_DISABLED", "Your institute's settings allow daily attendance only.", 400);
        if (configured == "PERIOD_WISE" && requested == AttendanceMode.Daily)
            throw new DomainException("ATTENDANCE_MODE_DISABLED", "Your institute's settings allow period-wise attendance only.", 400);
    }

    private Task<AttendanceSession?> FindSessionAsync(Guid yearId, Guid sectionId, DateOnly date, AttendanceMode mode, Guid? subjectId, Guid? slotId, CancellationToken ct) =>
        db.AttendanceSessions.FirstOrDefaultAsync(s =>
            s.AcademicYearId == yearId &&
            s.SectionId == sectionId &&
            s.AttendanceDate == date &&
            s.Mode == mode &&
            (mode == AttendanceMode.Daily || (s.SubjectId == subjectId && s.TimetableSlotId == slotId)), ct);

    private async Task<decimal> GetDecimalSettingAsync(string key, decimal fallback, CancellationToken ct)
    {
        var raw = await db.Settings.Where(s => s.Key == key).Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        return raw is not null && decimal.TryParse(raw.Trim('"'), out var val) ? val : fallback;
    }

    private async Task<Guid> ResolveYearIdAsync(Guid? yearId, CancellationToken ct) =>
        yearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => y.Id).FirstAsync(ct);

    private static string HashToken(string raw) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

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
}
