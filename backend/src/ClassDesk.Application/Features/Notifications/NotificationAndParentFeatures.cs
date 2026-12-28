using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Features.Attendance;
using ClassDesk.Application.Features.Fees;
using ClassDesk.Application.Features.Homework;
using ClassDesk.Application.Features.Marks;
using ClassDesk.Application.Features.Timetable;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Notifications;

public sealed record RegisterDeviceTokenRequest(string Token, string Platform = "android");
public sealed record UnregisterDeviceTokenRequest(string Token);
public sealed record NotificationLogItemDto(Guid Id, NotificationChannel Channel, string Title, string Body, NotificationStatus Status, DateTime? SentAtUtc, DateTime CreatedAtUtc);

public sealed record ParentChildDto(
    Guid StudentId,
    string FullName,
    string AdmissionNumber,
    string ClassRoomName,
    string SectionName,
    string RollNumber,
    bool IsPrimaryContact,
    bool IsActive);

public interface INotificationCenterService
{
    Task RegisterDeviceTokenAsync(RegisterDeviceTokenRequest request, CancellationToken ct = default);
    Task UnregisterDeviceTokenAsync(UnregisterDeviceTokenRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<NotificationLogItemDto>> GetMyNotificationsAsync(int limit = 25, CancellationToken ct = default);
    Task<int> RunScheduledRemindersAsync(CancellationToken ct = default);
}

public interface IParentPortalService
{
    Task<IReadOnlyList<ParentChildDto>> GetChildrenAsync(CancellationToken ct = default);
    Task<StudentAttendanceSummaryDto> GetChildAttendanceAsync(Guid studentId, Guid? academicYearId = null, CancellationToken ct = default);
    Task<StudentProgressDto> GetChildMarksAsync(Guid studentId, Guid? academicYearId = null, CancellationToken ct = default);
    Task<StudentFeeLedgerDto> GetChildFeesAsync(Guid studentId, Guid? academicYearId = null, CancellationToken ct = default);
    Task<byte[]> GetChildReportCardPdfAsync(Guid studentId, Guid? academicYearId, Guid examTypeId, CancellationToken ct = default);
    Task<IReadOnlyList<TimetableSlotDto>> GetChildTimetableAsync(Guid studentId, Guid? academicYearId = null, DateOnly? date = null, CancellationToken ct = default);
    Task<IReadOnlyList<AssignmentDto>> GetChildHomeworkAsync(Guid studentId, Guid? academicYearId = null, CancellationToken ct = default);
}

public sealed class NotificationCenterService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    INotificationSender sender) : INotificationCenterService
{
    public async Task RegisterDeviceTokenAsync(RegisterDeviceTokenRequest request, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var token = request.Token.Trim();
        if (string.IsNullOrEmpty(token))
            throw new DomainException("TOKEN_REQUIRED", "Device token is required.", 400);

        var existing = await db.DeviceTokens.FirstOrDefaultAsync(t => t.Token == token, ct);
        if (existing is null)
        {
            db.DeviceTokens.Add(new DeviceToken
            {
                UserId = uid,
                Token = token,
                Platform = request.Platform.Trim().ToLowerInvariant(),
                IsActive = true,
                LastSeenAtUtc = clock.UtcNow
            });
        }
        else
        {
            existing.UserId = uid;
            existing.Platform = request.Platform.Trim().ToLowerInvariant();
            existing.IsActive = true;
            existing.LastSeenAtUtc = clock.UtcNow;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task UnregisterDeviceTokenAsync(UnregisterDeviceTokenRequest request, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var token = await db.DeviceTokens.FirstOrDefaultAsync(t => t.UserId == uid && t.Token == request.Token.Trim(), ct);
        if (token is not null)
        {
            token.IsActive = false;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<IReadOnlyList<NotificationLogItemDto>> GetMyNotificationsAsync(int limit = 25, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        return await db.NotificationLogs.AsNoTracking()
            .Where(n => n.UserId == uid)
            .OrderByDescending(n => n.CreatedAtUtc)
            .Take(Math.Clamp(limit, 1, 100))
            .Select(n => new NotificationLogItemDto(n.Id, n.Channel, n.Title, n.Body, n.Status, n.SentAtUtc, n.CreatedAtUtc))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Deduplicated daily sweep:
    /// 1. Homework due in next 24h
    /// 2. Fee invoices due in 7 days, due today, or overdue
    /// </summary>
    public async Task<int> RunScheduledRemindersAsync(CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(now);
        var sent = 0;

        // No reminders for features the platform owner switched off for an institute.
        var switches = await db.Tenants.AsNoTracking().Select(t => new { t.Id, t.ModuleSettings }).ToListAsync(ct);
        var featureOff = (string module) => switches
            .Where(t => !InstituteModules.Enabled(t.ModuleSettings).Contains(module))
            .Select(t => t.Id)
            .ToHashSet();
        var homeworkOff = featureOff(InstituteModules.Homework);
        var feesOff = featureOff(InstituteModules.Fees);

        // 1. Homework due within next 24 hours
        var hwSoon = (await db.Assignments.AsNoTracking()
            .Where(a => a.DueAtUtc > now && a.DueAtUtc <= now.AddHours(24))
            .Select(a => new { a.Id, a.TenantId, a.AcademicYearId, a.SectionId, a.Title, a.DueAtUtc })
            .ToListAsync(ct))
            .Where(a => !homeworkOff.Contains(a.TenantId))
            .ToList();

        foreach (var hw in hwSoon)
        {
            var studentUsers = await db.StudentEnrollments.AsNoTracking()
                .Where(e => e.AcademicYearId == hw.AcademicYearId && e.SectionId == hw.SectionId && e.Status == EnrollmentStatus.Active)
                .Select(e => e.Student.UserId).Distinct().ToListAsync(ct);

            foreach (var uid in studentUsers)
            {
                var key = $"hw-due:{hw.Id}:{uid}";
                if (await db.NotificationLogs.AnyAsync(n => n.DedupKey == key, ct)) continue;
                await sender.SendAsync(uid, NotificationChannel.Push,
                    $"Homework Due Tomorrow: {hw.Title}",
                    $"Reminder: submit by {hw.DueAtUtc:yyyy-MM-dd HH:mm} UTC.",
                    dedupKey: key, ct: ct);
                sent++;
            }
        }

        // 2. Fee reminders: 7 days before due date, on due date, or overdue
        var feeDueInvoices = await db.Invoices.AsNoTracking()
            .Include(i => i.Student)
            .Where(i => i.PaidMinor < i.TotalMinor && i.Status != InvoiceStatus.Cancelled &&
                        (i.DueDate == today.AddDays(7) || i.DueDate == today || i.DueDate < today))
            .ToListAsync(ct);

        foreach (var inv in feeDueInvoices.Where(i => !feesOff.Contains(i.TenantId)))
        {
            var key = $"fee-sched:{inv.Id}:{today:yyyyMMdd}";
            if (await db.NotificationLogs.AnyAsync(n => n.DedupKey == key, ct)) continue;

            var due = inv.TotalMinor - inv.PaidMinor;
            var label = inv.DueDate > today ? "due in 7 days" : inv.DueDate == today ? "due today" : "overdue";
            await sender.SendAsync(inv.Student.UserId, NotificationChannel.Push,
                $"Fee Reminder ({inv.InvoiceNumber})",
                $"Balance of {Money.Format(due)} is {label}. Pay securely in ClassDesk.",
                dedupKey: key, ct: ct);
            sent++;
        }

        if (sent > 0) await db.SaveChangesAsync(ct);
        return sent;
    }
}

public sealed class ParentPortalService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IAttendanceService attendanceService,
    IMarksService marksService,
    IFeeService feeService,
    ITimetableService timetableService) : IParentPortalService
{
    public async Task<IReadOnlyList<ParentChildDto>> GetChildrenAsync(CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var activeYearId = await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);

        var links = await db.ParentStudents.AsNoTracking()
            .Include(ps => ps.Student).ThenInclude(s => s.Enrollments).ThenInclude(e => e.ClassRoom)
            .Include(ps => ps.Student).ThenInclude(s => s.Enrollments).ThenInclude(e => e.Section)
            .Where(ps => ps.Parent.UserId == uid)
            .ToListAsync(ct);

        return links.Select(ps =>
        {
            var en = ps.Student.Enrollments.FirstOrDefault(e => activeYearId == null || e.AcademicYearId == activeYearId)
                     ?? ps.Student.Enrollments.OrderByDescending(e => e.CreatedAtUtc).FirstOrDefault();
            return new ParentChildDto(
                ps.StudentId, ps.Student.FullName, ps.Student.AdmissionNumber,
                en?.ClassRoom.Name ?? "—", en?.Section.Name ?? "—", en?.RollNumber ?? "—",
                ps.IsPrimaryContact, ps.Student.IsActive);
        }).OrderBy(c => c.FullName).ToList();
    }

    public async Task<StudentAttendanceSummaryDto> GetChildAttendanceAsync(Guid studentId, Guid? academicYearId = null, CancellationToken ct = default)
    {
        await EnsureOwnsChildAsync(studentId, ct);
        return await attendanceService.GetStudentSummaryAsync(studentId, academicYearId, null, null, ct);
    }

    public async Task<StudentProgressDto> GetChildMarksAsync(Guid studentId, Guid? academicYearId = null, CancellationToken ct = default)
    {
        await EnsureOwnsChildAsync(studentId, ct);
        return await marksService.GetStudentProgressAsync(studentId, academicYearId, ct);
    }

    public async Task<StudentFeeLedgerDto> GetChildFeesAsync(Guid studentId, Guid? academicYearId = null, CancellationToken ct = default)
    {
        await EnsureOwnsChildAsync(studentId, ct);
        return await feeService.GetStudentLedgerAsync(studentId, academicYearId, ct);
    }

    public async Task<byte[]> GetChildReportCardPdfAsync(Guid studentId, Guid? academicYearId, Guid examTypeId, CancellationToken ct = default)
    {
        await EnsureOwnsChildAsync(studentId, ct);
        var yearId = academicYearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => y.Id).FirstAsync(ct);
        return await marksService.GenerateStudentReportCardPdfAsync(studentId, yearId, examTypeId, ct);
    }

    public async Task<IReadOnlyList<TimetableSlotDto>> GetChildTimetableAsync(
        Guid studentId, Guid? academicYearId = null, DateOnly? date = null, CancellationToken ct = default)
    {
        await EnsureOwnsChildAsync(studentId, ct);
        var yearId = academicYearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => y.Id).FirstAsync(ct);
        var sectionId = await db.StudentEnrollments.AsNoTracking()
            .Where(e => e.StudentId == studentId && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active)
            .Select(e => (Guid?)e.SectionId).FirstOrDefaultAsync(ct);
        if (!sectionId.HasValue) return [];
        return await timetableService.GetSectionTimetableAsync(sectionId.Value, yearId, date, ct);
    }

    public async Task<IReadOnlyList<AssignmentDto>> GetChildHomeworkAsync(
        Guid studentId, Guid? academicYearId = null, CancellationToken ct = default)
    {
        await EnsureOwnsChildAsync(studentId, ct);
        var yearId = academicYearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => y.Id).FirstAsync(ct);
        var sectionId = await db.StudentEnrollments.AsNoTracking()
            .Where(e => e.StudentId == studentId && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active)
            .Select(e => (Guid?)e.SectionId).FirstOrDefaultAsync(ct);
        if (!sectionId.HasValue) return [];

        var totalStudents = await db.StudentEnrollments.CountAsync(
            e => e.AcademicYearId == yearId && e.SectionId == sectionId.Value && e.Status == EnrollmentStatus.Active, ct);

        var items = await db.Assignments.AsNoTracking()
            .Include(a => a.Section).ThenInclude(s => s.ClassRoom)
            .Include(a => a.Subject)
            .Include(a => a.Teacher)
            .Include(a => a.Attachment)
            .Include(a => a.Submissions)
            .Where(a => a.AcademicYearId == yearId && a.SectionId == sectionId.Value)
            .OrderByDescending(a => a.DueAtUtc)
            .ToListAsync(ct);

        return items.Select(a =>
        {
            var childSub = a.Submissions.FirstOrDefault(s => s.StudentId == studentId);
            return new AssignmentDto(
                a.Id, a.AcademicYearId, a.SectionId, a.Section.ClassRoom.Name, a.Section.Name,
                a.SubjectId, a.Subject.Name, a.TeacherId, a.Teacher.FullName,
                a.Title, a.Description, a.DueAtUtc, a.MaxMarks,
                a.AttachmentId, a.Attachment?.OriginalFileName,
                a.Submissions.Count, totalStudents,
                childSub?.Status.ToString().ToUpperInvariant() ?? "PENDING",
                childSub?.MarksObtained,
                childSub?.Feedback,
                childSub?.SubmittedAtUtc,
                childSub?.AnswerText);
        }).ToList();
    }

    private async Task EnsureOwnsChildAsync(Guid studentId, CancellationToken ct)
    {
        if (currentUser.IsInRole(RoleCodes.Admin) || currentUser.IsInRole(RoleCodes.SuperAdmin)) return;
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var linked = await db.ParentStudents.AnyAsync(ps => ps.Parent.UserId == uid && ps.StudentId == studentId, ct);
        if (!linked)
            throw new DomainException("PARENT_CHILD_FORBIDDEN", "You can only access records for your linked children.", 403);
    }
}
