using ClassDesk.Application.Common.Helpers;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Features.Attendance;
using ClassDesk.Application.Features.Dashboard;
using ClassDesk.Application.Features.Exams;
using ClassDesk.Application.Features.Notices;
using ClassDesk.Application.Features.Notifications;
using ClassDesk.Application.Features.Timetable;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Mobile;

public sealed record StudentHomeSummaryDto(
    Guid StudentId,
    string FullName,
    string ClassRoomName,
    string SectionName,
    string RollNumber,
    IReadOnlyList<TimetableSlotDto> TodayClasses,
    decimal AttendancePercent,
    bool IsLowAttendance,
    int PendingHomeworkCount,
    IReadOnlyList<ExamSummaryDto> NextExams,
    long PendingFeesMinor,
    long OverdueFeesMinor,
    DateOnly? NextFeeDueDate);

public sealed record TeacherHomeSummaryDto(
    Guid TeacherId,
    string FullName,
    int AssignedSectionCount,
    IReadOnlyList<TimetableSlotDto> TodayClasses,
    int UnmarkedTodayCount,
    int PendingLeavesCount,
    int PendingHomeworkGradingCount,
    int PendingExamGradingCount);

public sealed record ParentSelectedChildHomeDto(
    Guid StudentId,
    string FullName,
    string ClassRoomName,
    string SectionName,
    string RollNumber,
    IReadOnlyList<TimetableSlotDto> TodayClasses,
    decimal AttendancePercent,
    bool IsLowAttendance,
    int PendingHomeworkCount,
    long PendingFeesMinor,
    long OverdueFeesMinor,
    DateOnly? NextFeeDueDate,
    decimal? LatestResultPercent);

public sealed record ParentHomeSummaryDto(
    IReadOnlyList<ParentChildDto> Children,
    Guid? SelectedChildId,
    ParentSelectedChildHomeDto? SelectedChild);

public sealed record AdminHomeSummaryDto(
    int TotalStudents,
    int ActiveStudents,
    decimal TodayAttendancePercent,
    long FeesCollectedMonthMinor,
    long FeesPendingMinor,
    long FeesOverdueMinor,
    PendingApprovalsCountDto PendingApprovals,
    int LowAttendanceStudentCount,
    int TodaySubstitutionsCount,
    int TodayCancelledPeriodsCount = 0);

public sealed record MobileHomeResponse(
    string ActiveRole,
    IReadOnlyList<string> AvailableRoles,
    DateTime ServerNowUtc,
    string CurrencyCode,
    Guid? AcademicYearId,
    string? AcademicYearName,
    int UnreadNoticesCount,
    StudentHomeSummaryDto? Student = null,
    TeacherHomeSummaryDto? Teacher = null,
    ParentHomeSummaryDto? Parent = null,
    AdminHomeSummaryDto? Admin = null);

public interface IMobileService
{
    Task<MobileHomeResponse> GetHomeAsync(string? activeRole = null, Guid? childStudentId = null, CancellationToken ct = default);
}

public sealed class MobileService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ITimetableService timetableService,
    INoticeService noticeService,
    IDashboardService dashboardService,
    IParentPortalService parentPortalService) : IMobileService
{
    public async Task<MobileHomeResponse> GetHomeAsync(string? activeRole = null, Guid? childStudentId = null, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var availableRoles = ResolveAvailableMobileRoles();

        if (availableRoles.Count == 0)
        {
            if (currentUser.IsInRole(RoleCodes.Accountant))
                throw new DomainException("MOBILE_ROLE_WEB_ONLY", "Accountant accounts use the ClassDesk Admin Web panel.", 403);
            throw new DomainException("MOBILE_ROLE_UNSUPPORTED", "Your account does not have a mobile app role assigned.", 403);
        }

        var resolvedRole = string.IsNullOrWhiteSpace(activeRole)
            ? availableRoles[0]
            : activeRole.Trim().ToUpperInvariant();

        if (resolvedRole == RoleCodes.SuperAdmin)
            resolvedRole = RoleCodes.Admin;

        if (!availableRoles.Contains(resolvedRole, StringComparer.OrdinalIgnoreCase))
            throw new DomainException("ROLE_NOT_ASSIGNED", $"Role '{resolvedRole}' is not assigned to your account.", 403);

        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(now);
        var activeYear = await db.AcademicYears.AsNoTracking().FirstOrDefaultAsync(y => y.IsActive, ct);
        var myNotices = await noticeService.ListMyAsync(ct);
        var unreadNotices = myNotices.Count(n => !n.IsRead);

        var lowThreshold = await GetDecimalSettingAsync("attendance.lowThresholdPercent", 75m, ct);

        return resolvedRole switch
        {
            RoleCodes.Student => new MobileHomeResponse(
                resolvedRole, availableRoles, now, Money.DefaultCurrency, activeYear?.Id, activeYear?.Name, unreadNotices,
                Student: activeYear is null ? null : await BuildStudentHomeAsync(uid, activeYear.Id, today, now, lowThreshold, ct)),

            RoleCodes.Teacher => new MobileHomeResponse(
                resolvedRole, availableRoles, now, Money.DefaultCurrency, activeYear?.Id, activeYear?.Name, unreadNotices,
                Teacher: activeYear is null ? null : await BuildTeacherHomeAsync(uid, activeYear.Id, today, ct)),

            RoleCodes.Parent => new MobileHomeResponse(
                resolvedRole, availableRoles, now, Money.DefaultCurrency, activeYear?.Id, activeYear?.Name, unreadNotices,
                Parent: await BuildParentHomeAsync(uid, activeYear?.Id, childStudentId, today, lowThreshold, ct)),

            RoleCodes.Admin => new MobileHomeResponse(
                resolvedRole, availableRoles, now, Money.DefaultCurrency, activeYear?.Id, activeYear?.Name, unreadNotices,
                Admin: await BuildAdminHomeAsync(activeYear?.Id, today, lowThreshold, ct)),

            _ => throw new DomainException("MOBILE_ROLE_UNSUPPORTED", "Unsupported mobile role.", 403)
        };
    }

    private List<string> ResolveAvailableMobileRoles()
    {
        var list = new List<string>();
        if (TeacherScopeHelper.IsAdmin(currentUser)) list.Add(RoleCodes.Admin);
        if (currentUser.IsInRole(RoleCodes.Teacher)) list.Add(RoleCodes.Teacher);
        if (currentUser.IsInRole(RoleCodes.Parent)) list.Add(RoleCodes.Parent);
        if (currentUser.IsInRole(RoleCodes.Student)) list.Add(RoleCodes.Student);
        return list;
    }

    private async Task<StudentHomeSummaryDto?> BuildStudentHomeAsync(
        Guid uid, Guid yearId, DateOnly today, DateTime now, decimal lowThreshold, CancellationToken ct)
    {
        var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid, ct);
        if (student is null) return null;

        var en = await db.StudentEnrollments.AsNoTracking()
            .Include(e => e.ClassRoom)
            .Include(e => e.Section)
            .FirstOrDefaultAsync(e => e.StudentId == student.Id && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active, ct);

        if (en is null)
        {
            return new StudentHomeSummaryDto(
                student.Id, student.FullName, "—", "—", "—", [], 0m, false, 0, [], 0, 0, null);
        }

        var todayClasses = (await timetableService.GetSectionTimetableAsync(en.SectionId, yearId, today, ct))
            .Where(s => s.DayOfWeek == today.DayOfWeek)
            .OrderBy(s => s.StartTime).ToList();

        var (attPct, isLow) = await GetStudentAttendancePercentAsync(student.Id, yearId, lowThreshold, ct);
        var pendingHw = await GetPendingHomeworkCountAsync(student.Id, en.SectionId, yearId, ct);

        var nextExamsRaw = await db.Exams.AsNoTracking()
            .Include(e => e.ExamType).Include(e => e.Section).ThenInclude(s => s.ClassRoom)
            .Include(e => e.Subject).Include(e => e.Questions).Include(e => e.Attempts)
            .Where(e => e.AcademicYearId == yearId && e.SectionId == en.SectionId && e.Status == ExamStatus.Published && e.EndsAtUtc >= now)
            .OrderBy(e => e.StartsAtUtc)
            .Take(3)
            .ToListAsync(ct);

        var nextExams = nextExamsRaw.Select(e =>
        {
            var mine = e.Attempts.Where(a => a.StudentId == student.Id).OrderByDescending(a => a.AttemptNumber).FirstOrDefault();
            return new ExamSummaryDto(
                e.Id, e.AcademicYearId, e.ExamTypeId, e.ExamType.Name,
                e.SectionId, e.Section.ClassRoom.Name, e.Section.Name,
                e.SubjectId, e.Subject.Name, e.Title, e.Instructions,
                e.StartsAtUtc, e.EndsAtUtc, e.DurationMinutes, e.TotalMarks, e.PassingMarks,
                e.NegativeMarkingEnabled, e.Questions.Count, e.Attempts.Count,
                e.MaxViolationsBeforeAutoSubmit, e.Status, mine?.Status.ToString(), mine?.FinalScore);
        }).ToList();

        var (pendingFees, overdueFees, nextDue) = await GetStudentFeeTotalsAsync(student.Id, yearId, today, ct);

        return new StudentHomeSummaryDto(
            student.Id, student.FullName, en.ClassRoom.Name, en.Section.Name, en.RollNumber,
            todayClasses, attPct, isLow, pendingHw, nextExams, pendingFees, overdueFees, nextDue);
    }

    private async Task<TeacherHomeSummaryDto?> BuildTeacherHomeAsync(Guid uid, Guid yearId, DateOnly today, CancellationToken ct)
    {
        var teacher = await db.Teachers.AsNoTracking().FirstOrDefaultAsync(t => t.UserId == uid && t.IsActive, ct);
        if (teacher is null) return null;

        var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
        var secList = scope.SectionIds.ToList();

        var subSlotIds = await db.TimetableSubstitutions.AsNoTracking()
            .Where(sub => sub.SubstitutionDate == today && sub.SubstituteTeacherId == teacher.Id && sub.Status == SubstitutionStatus.Assigned)
            .Select(sub => sub.TimetableSlotId).ToListAsync(ct);

        var regularToday = (await timetableService.GetTeacherTimetableAsync(teacher.Id, yearId, today, ct))
            .Where(s => s.DayOfWeek == today.DayOfWeek).ToList();

        var subSlots = new List<TimetableSlotDto>();
        if (subSlotIds.Count > 0)
        {
            var rawSubSections = await db.TimetableSlots.AsNoTracking()
                .Where(s => subSlotIds.Contains(s.Id))
                .Select(s => s.SectionId).Distinct().ToListAsync(ct);
            foreach (var secId in rawSubSections)
            {
                var secSlots = await timetableService.GetSectionTimetableAsync(secId, yearId, today, ct);
                subSlots.AddRange(secSlots.Where(s => subSlotIds.Contains(s.Id)));
            }
        }

        var todayClasses = regularToday.Concat(subSlots)
            .DistinctBy(s => s.Id)
            .OrderBy(s => s.StartTime).ToList();

        var markedTodaySectionIds = (await db.AttendanceSessions.AsNoTracking()
            .Where(s => s.AcademicYearId == yearId && s.AttendanceDate == today && secList.Contains(s.SectionId))
            .Select(s => s.SectionId).Distinct().ToListAsync(ct)).ToHashSet();

        // A class whose periods are all cancelled today has nothing to mark.
        var unmarkedTodayCount = todayClasses.Where(c => !c.IsCancelled).Select(c => c.SectionId).Distinct().Count(id => !markedTodaySectionIds.Contains(id));

        var pendingLeaves = secList.Count == 0 ? 0 : await db.LeaveRequests.AsNoTracking()
            .CountAsync(l => l.Status == LeaveRequestStatus.Pending &&
                l.Student.Enrollments.Any(e => e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active && secList.Contains(e.SectionId)), ct);

        var pendingHwGrading = await db.Submissions.AsNoTracking()
            .CountAsync(s => s.Status != SubmissionStatus.Graded &&
                (s.Assignment.TeacherId == teacher.Id || secList.Contains(s.Assignment.SectionId)), ct);

        var pendingExamGrading = await db.ExamAttempts.AsNoTracking()
            .CountAsync(a => (a.Status == ExamAttemptStatus.Submitted || a.Status == ExamAttemptStatus.AutoSubmitted) &&
                (a.Exam.CreatedByTeacherId == teacher.Id || secList.Contains(a.Exam.SectionId)), ct);

        return new TeacherHomeSummaryDto(
            teacher.Id, teacher.FullName, secList.Count, todayClasses,
            unmarkedTodayCount, pendingLeaves, pendingHwGrading, pendingExamGrading);
    }

    private async Task<ParentHomeSummaryDto> BuildParentHomeAsync(
        Guid uid, Guid? yearId, Guid? requestedChildId, DateOnly today, decimal lowThreshold, CancellationToken ct)
    {
        var children = await parentPortalService.GetChildrenAsync(ct);
        if (children.Count == 0)
            return new ParentHomeSummaryDto([], null, null);

        Guid selectedId;
        if (requestedChildId.HasValue)
        {
            if (children.All(c => c.StudentId != requestedChildId.Value))
                throw new DomainException("PARENT_CHILD_FORBIDDEN", "You can only access records for your linked children.", 403);
            selectedId = requestedChildId.Value;
        }
        else
        {
            selectedId = children[0].StudentId;
        }

        var meta = children.First(c => c.StudentId == selectedId);
        if (!yearId.HasValue)
            return new ParentHomeSummaryDto(children, selectedId, null);

        var en = await db.StudentEnrollments.AsNoTracking()
            .FirstOrDefaultAsync(e => e.StudentId == selectedId && e.AcademicYearId == yearId.Value && e.Status == EnrollmentStatus.Active, ct);

        var todayClasses = en is null ? [] : (await timetableService.GetSectionTimetableAsync(en.SectionId, yearId.Value, today, ct))
            .Where(s => s.DayOfWeek == today.DayOfWeek)
            .OrderBy(s => s.StartTime).ToList();

        var (attPct, isLow) = await GetStudentAttendancePercentAsync(selectedId, yearId.Value, lowThreshold, ct);
        var pendingHw = en is null ? 0 : await GetPendingHomeworkCountAsync(selectedId, en.SectionId, yearId.Value, ct);
        var (pendingFees, overdueFees, nextDue) = await GetStudentFeeTotalsAsync(selectedId, yearId.Value, today, ct);

        var marks = await db.MarkEntries.AsNoTracking()
            .Where(m => m.StudentId == selectedId && m.AcademicYearId == yearId.Value)
            .Select(m => new { m.ExamTypeId, m.ExamType.SortOrder, m.MarksObtained, m.MaxMarks })
            .ToListAsync(ct);
        var latestGroup = marks.GroupBy(m => new { m.ExamTypeId, m.SortOrder })
            .OrderByDescending(g => g.Key.SortOrder)
            .FirstOrDefault();
        decimal? latestResultPct = latestGroup is null ? null :
            Math.Round(latestGroup.Sum(x => x.MarksObtained) * 100m /
                Math.Max(1m, latestGroup.Sum(x => x.MaxMarks)), 1);

        var selected = new ParentSelectedChildHomeDto(
            meta.StudentId, meta.FullName, meta.ClassRoomName, meta.SectionName, meta.RollNumber,
            todayClasses, attPct, isLow, pendingHw, pendingFees, overdueFees, nextDue, latestResultPct);

        return new ParentHomeSummaryDto(children, selectedId, selected);
    }

    private async Task<AdminHomeSummaryDto> BuildAdminHomeAsync(Guid? yearId, DateOnly today, decimal lowThreshold, CancellationToken ct)
    {
        var totalStudents = await db.Students.CountAsync(ct);
        var activeStudents = await db.Students.CountAsync(s => s.IsActive, ct);

        var todayAtt = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.Session.AttendanceDate == today && (yearId == null || r.Session.AcademicYearId == yearId.Value))
            .GroupBy(_ => 1)
            .Select(g => new { Total = g.Count(), Present = g.Count(x => x.Status == AttendanceStatus.Present || x.Status == AttendanceStatus.Late) })
            .FirstOrDefaultAsync(ct);
        var todayAttPct = todayAtt is null || todayAtt.Total == 0 ? 0m : Math.Round(todayAtt.Present * 100m / todayAtt.Total, 1);

        var monthStartUtc = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var feesCollectedMonth = await db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Succeeded && p.PaidAtUtc >= monthStartUtc)
            .SumAsync(p => (long?)p.AmountMinor, ct) ?? 0L;

        var invs = await db.Invoices.AsNoTracking()
            .Where(i => i.Status != InvoiceStatus.Cancelled && (yearId == null || i.AcademicYearId == yearId.Value))
            .Select(i => new { i.TotalMinor, i.PaidMinor, i.DueDate }).ToListAsync(ct);
        var feesPending = invs.Sum(i => Math.Max(0, i.TotalMinor - i.PaidMinor));
        var feesOverdue = invs.Where(i => i.DueDate < today).Sum(i => Math.Max(0, i.TotalMinor - i.PaidMinor));

        var approvals = await dashboardService.GetPendingApprovalsCountAsync(ct);

        var attGrouped = yearId is null ? [] : await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.Session.AcademicYearId == yearId.Value)
            .GroupBy(r => r.StudentId)
            .Select(g => new
            {
                Total = g.Count(),
                Present = g.Count(x => x.Status == AttendanceStatus.Present),
                Late = g.Count(x => x.Status == AttendanceStatus.Late)
            }).ToListAsync(ct);
        var lowCount = attGrouped.Count(g => AttendanceCalculator.IsLow(AttendanceCalculator.ComputePercentage(g.Present, g.Late, g.Total), lowThreshold, g.Total));

        var subsToday = await db.TimetableSubstitutions.CountAsync(s => s.SubstitutionDate == today && s.Status == SubstitutionStatus.Assigned, ct);
        var cancelledToday = await db.TimetableSubstitutions.CountAsync(s => s.SubstitutionDate == today && s.Status == SubstitutionStatus.Cancelled, ct);

        return new AdminHomeSummaryDto(
            totalStudents, activeStudents, todayAttPct, feesCollectedMonth, feesPending, feesOverdue, approvals, lowCount, subsToday, cancelledToday);
    }

    private async Task<(decimal Percent, bool IsLow)> GetStudentAttendancePercentAsync(Guid studentId, Guid yearId, decimal threshold, CancellationToken ct)
    {
        var att = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.StudentId == studentId && r.Session.AcademicYearId == yearId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Present = g.Count(x => x.Status == AttendanceStatus.Present),
                Late = g.Count(x => x.Status == AttendanceStatus.Late)
            }).FirstOrDefaultAsync(ct);
        if (att is null || att.Total == 0) return (0m, false);
        var pct = AttendanceCalculator.ComputePercentage(att.Present, att.Late, att.Total);
        return (pct, AttendanceCalculator.IsLow(pct, threshold, att.Total));
    }

    private async Task<int> GetPendingHomeworkCountAsync(Guid studentId, Guid sectionId, Guid yearId, CancellationToken ct)
    {
        var assignments = await db.Assignments.AsNoTracking()
            .Where(a => a.AcademicYearId == yearId && a.SectionId == sectionId)
            .Select(a => a.Id).ToListAsync(ct);
        if (assignments.Count == 0) return 0;
        var submitted = await db.Submissions.AsNoTracking()
            .Where(s => s.StudentId == studentId && assignments.Contains(s.AssignmentId))
            .Select(s => s.AssignmentId).Distinct().CountAsync(ct);
        return Math.Max(0, assignments.Count - submitted);
    }

    private async Task<(long PendingMinor, long OverdueMinor, DateOnly? NextDue)> GetStudentFeeTotalsAsync(
        Guid studentId, Guid yearId, DateOnly today, CancellationToken ct)
    {
        var invs = await db.Invoices.AsNoTracking()
            .Where(i => i.StudentId == studentId && i.AcademicYearId == yearId && i.Status != InvoiceStatus.Cancelled && i.PaidMinor < i.TotalMinor)
            .Select(i => new { i.TotalMinor, i.PaidMinor, i.DueDate }).ToListAsync(ct);
        if (invs.Count == 0) return (0, 0, null);
        var pending = invs.Sum(i => i.TotalMinor - i.PaidMinor);
        var overdue = invs.Where(i => i.DueDate < today).Sum(i => i.TotalMinor - i.PaidMinor);
        var nextDue = invs.Min(i => i.DueDate);
        return (pending, overdue, nextDue);
    }

    private async Task<decimal> GetDecimalSettingAsync(string key, decimal fallback, CancellationToken ct)
    {
        var raw = await db.Settings.Where(s => s.Key == key).Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        return raw is not null && decimal.TryParse(raw.Trim('"'), out var val) ? val : fallback;
    }
}
