using System.Text.Json;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Features.Attendance;
using ClassDesk.Application.Features.Fees;
using ClassDesk.Application.Features.Marks;
using ClassDesk.Application.Features.Modules;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Dashboard;

public sealed record DateRangeFilter(string Preset, DateOnly FromDate, DateOnly ToDate, Guid AcademicYearId);

public sealed record ClassEnrollmentPoint(string ClassName, int Students, int Capacity);
public sealed record DailyAttendancePoint(string Date, decimal Percentage, int Present, int Absent);
public sealed record SubjectAvgPoint(string SubjectName, decimal AveragePercent);
public sealed record TopStudentPoint(Guid StudentId, string FullName, string ClassName, decimal Percentage);
public sealed record TeacherActivityPoint(Guid TeacherId, string FullName, int AssignedSubjects, int AttendanceSessionsMarked, int HomeworkPosted);
public sealed record ExamStatusSummary(int Upcoming, int Running, int Completed, decimal AverageScorePercent);
public sealed record HomeworkSummary(int TotalAssignments, int TotalSubmissions, int ExpectedSubmissions, decimal SubmissionRatePercent);

public sealed record AdminDashboardDto(
    DateRangeFilter Filter,
    string CurrencyCode,
    // Students
    int TotalStudents,
    int ActiveStudents,
    int InactiveStudents,
    int NewAdmissions,
    IReadOnlyList<ClassEnrollmentPoint> StudentsByClass,
    // Attendance
    decimal OverallAttendancePercent,
    IReadOnlyList<DailyAttendancePoint> AttendanceTrend,
    IReadOnlyList<LowAttendanceStudentDto> LowestAttendanceStudents,
    // Fees
    long FeesExpectedMinor,
    long FeesCollectedMinor,
    long FeesPendingMinor,
    long FeesOverdueMinor,
    IReadOnlyList<MonthlyCollectionPoint> MonthlyFeeCollections,
    IReadOnlyList<ModeBreakdownPoint> FeeByPaymentMode,
    IReadOnlyList<ClassDuesPoint> FeeByClass,
    IReadOnlyList<DefaulterDto> TopDefaulters,
    // Academics
    decimal OverallPassPercent,
    IReadOnlyList<SubjectAvgPoint> AverageBySubject,
    IReadOnlyList<TopStudentPoint> TopPerformers,
    IReadOnlyList<TopStudentPoint> StudentsNeedingSupport,
    // Exams, Homework, Teachers
    ExamStatusSummary Exams,
    HomeworkSummary Homework,
    IReadOnlyList<TeacherActivityPoint> TeacherActivity);

public sealed record SearchHitDto(string Kind, Guid Id, string Title, string Subtitle, string Route);
public sealed record GlobalSearchResultDto(
    IReadOnlyList<SearchHitDto> Students,
    IReadOnlyList<SearchHitDto> Teachers,
    IReadOnlyList<SearchHitDto> Invoices);

public sealed record SettingItemDto(Guid Id, string Key, string ValueJson, string Category, string? Description);
public sealed record UpdateSettingsRequest(IReadOnlyList<UpdateSettingEntry> Items);
public sealed record UpdateSettingEntry(string Key, string ValueJson);

public sealed record PendingApprovalsCountDto(int PendingDiscounts, int PendingRefunds, int PendingExams, int PendingLeaves, int Total);

public interface IDashboardService
{
    Task<AdminDashboardDto> GetDashboardAsync(string preset, DateOnly? fromDate, DateOnly? toDate, Guid? academicYearId, CancellationToken ct = default);
    Task<PendingApprovalsCountDto> GetPendingApprovalsCountAsync(CancellationToken ct = default);
    Task<GlobalSearchResultDto> SearchAsync(string query, CancellationToken ct = default);
    Task<IReadOnlyList<SettingItemDto>> GetSettingsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<SettingItemDto>> UpdateSettingsAsync(UpdateSettingsRequest request, CancellationToken ct = default);
    Task<object> BuildBackupExportAsync(CancellationToken ct = default);
}

public sealed class DashboardService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    IInstituteModuleService modules) : IDashboardService
{
    /// <summary>Is the feature on for the institute being worked in? (Always true on the platform console.)</summary>
    private async Task<bool> FeatureOnAsync(string module, CancellationToken ct) =>
        (await modules.GetForCurrentInstituteAsync(ct))?.Contains(module) ?? true;

    public async Task<AdminDashboardDto> GetDashboardAsync(string preset, DateOnly? fromDate, DateOnly? toDate, Guid? academicYearId, CancellationToken ct = default)
    {
        var year = academicYearId.HasValue
            ? await db.AcademicYears.AsNoTracking().FirstOrDefaultAsync(y => y.Id == academicYearId.Value, ct)
                ?? throw new DomainException("ACADEMIC_YEAR_NOT_FOUND", "Selected academic year was not found for this institute.", 404)
            : await db.AcademicYears.AsNoTracking().FirstOrDefaultAsync(y => y.IsActive, ct)
                ?? await db.AcademicYears.AsNoTracking().OrderByDescending(y => y.StartDate).FirstOrDefaultAsync(ct)
                ?? throw new DomainException("ACADEMIC_YEAR_NOT_FOUND", "No academic year configured for this institute.", 404);

        var today = DateOnly.FromDateTime(clock.UtcNow);
        var (start, end) = ResolveRange(preset, fromDate, toDate, year.StartDate, year.EndDate, today);

        // --- Students (1 query instead of 3 separate COUNT roundtrips) ---
        var studentDates = await db.Students.AsNoTracking()
            .Select(s => new { s.IsActive, s.AdmittedOn })
            .ToListAsync(ct);
        var totalStudents = studentDates.Count;
        var activeStudents = studentDates.Count(s => s.IsActive);
        var newAdmissions = studentDates.Count(s => s.AdmittedOn >= start && s.AdmittedOn <= end);

        var classes = await db.ClassRooms.AsNoTracking().Include(c => c.Sections).OrderBy(c => c.SortOrder).ToListAsync(ct);

        // --- Enrollments (1 query instead of 4 separate StudentEnrollments roundtrips) ---
        var yearEnrollments = await db.StudentEnrollments.AsNoTracking()
            .Where(e => e.AcademicYearId == year.Id)
            .Select(e => new
            {
                e.StudentId,
                e.ClassRoomId,
                e.SectionId,
                e.Status,
                StudentName = e.Student.FullName,
                e.Student.AdmissionNumber,
                ClassName = e.ClassRoom.Name,
                SectionName = e.Section.Name
            })
            .ToListAsync(ct);

        var enrollCounts = yearEnrollments
            .Where(e => e.Status == EnrollmentStatus.Active)
            .GroupBy(e => e.ClassRoomId)
            .ToDictionary(g => g.Key, g => g.Count());

        var studentsByClass = classes.Select(c => new ClassEnrollmentPoint(
            c.Name, enrollCounts.GetValueOrDefault(c.Id, 0), c.Sections.Sum(s => s.Capacity))).ToList();

        // --- Attendance (1 projection query instead of 2 separate AttendanceRecords scans) ---
        var attRows = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.Session.AcademicYearId == year.Id)
            .Select(r => new { Date = r.Session.AttendanceDate, r.StudentId, r.Status })
            .ToListAsync(ct);

        var attByDate = attRows
            .Where(r => r.Date >= start && r.Date <= end)
            .GroupBy(r => r.Date)
            .Select(g => new
            {
                Date = g.Key,
                Present = g.Count(x => x.Status == AttendanceStatus.Present || x.Status == AttendanceStatus.Late),
                Absent = g.Count(x => x.Status == AttendanceStatus.Absent),
                Total = g.Count()
            })
            .OrderBy(x => x.Date)
            .ToList();

        var attTotal = attByDate.Sum(x => x.Total);
        var attPresent = attByDate.Sum(x => x.Present);
        var overallAttPct = attTotal == 0 ? 0m : Math.Round(attPresent * 100m / attTotal, 1);

        var attTrend = attByDate.Select(x => new DailyAttendancePoint(
            x.Date.ToString("yyyy-MM-dd"),
            x.Total == 0 ? 0m : Math.Round(x.Present * 100m / x.Total, 1),
            x.Present, x.Absent)).ToList();

        var lowStudentIds = attRows
            .GroupBy(r => r.StudentId)
            .Select(g => new
            {
                StudentId = g.Key,
                Present = g.Count(x => x.Status == AttendanceStatus.Present),
                Late = g.Count(x => x.Status == AttendanceStatus.Late),
                Absent = g.Count(x => x.Status == AttendanceStatus.Absent),
                Total = g.Count()
            })
            .Select(g => new { g, Pct = g.Total == 0 ? 100m : Math.Round((g.Present + g.Late) * 100m / g.Total, 1) })
            .OrderBy(x => x.Pct)
            .Take(5)
            .ToList();

        var enrollByStudent = yearEnrollments
            .GroupBy(e => e.StudentId)
            .ToDictionary(g => g.Key, g => g.First());

        var lowestAtt = lowStudentIds
            .Where(x => enrollByStudent.ContainsKey(x.g.StudentId))
            .Select(x =>
            {
                var e = enrollByStudent[x.g.StudentId];
                return new LowAttendanceStudentDto(e.StudentId, e.StudentName, e.AdmissionNumber,
                    e.ClassName, e.SectionName, x.g.Present, x.g.Late, x.g.Absent, x.g.Total, x.Pct);
            }).ToList();

        // --- Fees ---
        var invs = await db.Invoices.AsNoTracking()
            .Where(i => i.AcademicYearId == year.Id && i.Status != InvoiceStatus.Cancelled)
            .Select(i => new
            {
                i.StudentId, i.TotalMinor, i.PaidMinor, i.DueDate,
                StudentName = i.Student.FullName,
                Admission = i.Student.AdmissionNumber
            }).ToListAsync(ct);

        var feesExp = invs.Sum(i => i.TotalMinor);
        var feesCol = invs.Sum(i => i.PaidMinor);
        var feesPen = invs.Sum(i => Math.Max(0, i.TotalMinor - i.PaidMinor));
        var feesOvd = invs.Where(i => i.DueDate < today).Sum(i => Math.Max(0, i.TotalMinor - i.PaidMinor));

        var startUtc = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var endUtc = end.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
        var payments = await db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Succeeded && p.PaidAtUtc.HasValue && p.PaidAtUtc.Value >= startUtc && p.PaidAtUtc.Value <= endUtc)
            .Select(p => new { p.Mode, p.AmountMinor, PaidAt = p.PaidAtUtc!.Value }).ToListAsync(ct);

        var monthlyFees = payments.GroupBy(p => p.PaidAt.ToString("yyyy-MM")).OrderBy(g => g.Key)
            .Select(g => new MonthlyCollectionPoint(g.Key, g.Sum(x => x.AmountMinor), g.Count())).ToList();
        var feeByMode = payments.GroupBy(p => p.Mode.ToString())
            .Select(g => new ModeBreakdownPoint(g.Key, g.Sum(x => x.AmountMinor), g.Count())).ToList();
        var feeByClass = invs
            .GroupBy(i => enrollByStudent.TryGetValue(i.StudentId, out var en) ? en.ClassName : "—")
            .OrderBy(g => g.Key)
            .Select(g => new ClassDuesPoint(g.Key, g.Sum(x => x.TotalMinor), g.Sum(x => x.PaidMinor), g.Sum(x => Math.Max(0, x.TotalMinor - x.PaidMinor)))).ToList();

        var topDefaulters = invs
            .Where(i => i.DueDate < today && i.PaidMinor < i.TotalMinor)
            .GroupBy(i => i.StudentId)
            .Select(g =>
            {
                var f = g.First();
                var oldest = g.Min(x => x.DueDate);
                enrollByStudent.TryGetValue(f.StudentId, out var en);
                return new DefaulterDto(f.StudentId, f.StudentName, f.Admission, en?.ClassName ?? "—", en?.SectionName ?? "—", null,
                    g.Count(), g.Sum(x => x.TotalMinor - x.PaidMinor), today.DayNumber - oldest.DayNumber, oldest);
            })
            .OrderByDescending(d => d.OverdueAmountMinor)
            .Take(5)
            .ToList();

        // --- Academics ---
        var marks = await db.MarkEntries.AsNoTracking()
            .Where(m => m.AcademicYearId == year.Id)
            .Select(m => new { m.StudentId, StudentName = m.Student.FullName, SubjectName = m.Subject.Name, m.MarksObtained, m.MaxMarks })
            .ToListAsync(ct);

        var avgBySub = marks.GroupBy(m => m.SubjectName).OrderBy(g => g.Key)
            .Select(g => new SubjectAvgPoint(
                g.Key,
                Math.Round(g.Average(x => x.MaxMarks <= 0 ? 0m : x.MarksObtained * 100m / x.MaxMarks), 1)))
            .ToList();

        var stuPerf = marks.GroupBy(m => new { m.StudentId, m.StudentName })
            .Select(g => new
            {
                g.Key.StudentId,
                FullName = g.Key.StudentName,
                Pct = Math.Round(g.Average(x => x.MaxMarks <= 0 ? 0m : x.MarksObtained * 100m / x.MaxMarks), 1)
            }).ToList();

        var overallPassPct = stuPerf.Count == 0 ? 0m : Math.Round(stuPerf.Count(x => x.Pct >= 35m) * 100m / stuPerf.Count, 1);

        var topPerformers = stuPerf.OrderByDescending(x => x.Pct).Take(5)
            .Select(x => new TopStudentPoint(x.StudentId, x.FullName, enrollByStudent.TryGetValue(x.StudentId, out var en) ? en.ClassName : "—", x.Pct)).ToList();
        var needingSupport = stuPerf.OrderBy(x => x.Pct).Take(5)
            .Select(x => new TopStudentPoint(x.StudentId, x.FullName, enrollByStudent.TryGetValue(x.StudentId, out var en) ? en.ClassName : "—", x.Pct)).ToList();

        // --- Exams ---
        var now = clock.UtcNow;
        var exams = await db.Exams.AsNoTracking()
            .Where(e => e.AcademicYearId == year.Id)
            .Select(e => new
            {
                e.Status, e.StartsAtUtc, e.EndsAtUtc, e.TotalMarks,
                FinalScores = e.Attempts.Where(a => a.FinalScore.HasValue).Select(a => a.FinalScore!.Value).ToList()
            })
            .ToListAsync(ct);
        var upcoming = exams.Count(e => e.Status == ExamStatus.Published && e.StartsAtUtc > now);
        var running = exams.Count(e => e.Status == ExamStatus.Published && e.StartsAtUtc <= now && e.EndsAtUtc >= now);
        var completed = exams.Count(e => e.Status == ExamStatus.Closed || (e.Status == ExamStatus.Published && e.EndsAtUtc < now));
        var gradedScores = exams.SelectMany(e => e.FinalScores
            .Select(score => e.TotalMarks <= 0 ? 0m : score * 100m / e.TotalMarks)).ToList();
        var examAvg = gradedScores.Count == 0 ? 0m : Math.Round(gradedScores.Average(), 1);

        // --- Homework (reuses yearEnrollments & supplies teacher homework counts with 0 extra DB queries) ---
        var assignments = await db.Assignments.AsNoTracking()
            .Where(a => a.AcademicYearId == year.Id)
            .Select(a => new { a.SectionId, a.TeacherId, SubmissionCount = a.Submissions.Count })
            .ToListAsync(ct);
        var secCounts = yearEnrollments
            .Where(e => e.Status == EnrollmentStatus.Active)
            .GroupBy(e => e.SectionId)
            .ToDictionary(g => g.Key, g => g.Count());
        var expSubs = assignments.Sum(a => secCounts.GetValueOrDefault(a.SectionId, 0));
        var totalSubs = assignments.Sum(a => a.SubmissionCount);
        var hwRate = expSubs == 0 ? 0m : Math.Round(totalSubs * 100m / expSubs, 1);

        // --- Teachers ---
        var teachers = await db.Teachers.AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.FullName)
            .Select(t => new { t.Id, t.FullName })
            .ToListAsync(ct);
        var tAssign = await db.TeacherSubjectAssignments.AsNoTracking()
            .Where(a => a.AcademicYearId == year.Id).GroupBy(a => a.TeacherId)
            .Select(g => new { g.Key, Cnt = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Cnt, ct);
        var tAtt = await db.AttendanceSessions.AsNoTracking()
            .Where(s => s.AcademicYearId == year.Id).GroupBy(s => s.MarkedByTeacherId)
            .Select(g => new { g.Key, Cnt = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Cnt, ct);
        var tHw = assignments.GroupBy(a => a.TeacherId).ToDictionary(g => g.Key, g => g.Count());

        var teacherActivity = teachers.Select(t => new TeacherActivityPoint(
            t.Id, t.FullName, tAssign.GetValueOrDefault(t.Id, 0), tAtt.GetValueOrDefault(t.Id, 0), tHw.GetValueOrDefault(t.Id, 0))).ToList();

        return new AdminDashboardDto(
            new DateRangeFilter(preset, start, end, year.Id),
            Money.DefaultCurrency,
            totalStudents, activeStudents, totalStudents - activeStudents, newAdmissions, studentsByClass,
            overallAttPct, attTrend, lowestAtt,
            feesExp, feesCol, feesPen, feesOvd, monthlyFees, feeByMode, feeByClass, topDefaulters,
            overallPassPct, avgBySub, topPerformers, needingSupport,
            new ExamStatusSummary(upcoming, running, completed, examAvg),
            new HomeworkSummary(assignments.Count, totalSubs, expSubs, hwRate),
            teacherActivity);
    }

    public async Task<PendingApprovalsCountDto> GetPendingApprovalsCountAsync(CancellationToken ct = default)
    {
        // Nothing waits on a feature that is switched off for the institute.
        var feesOn = await FeatureOnAsync(InstituteModules.Fees, ct);
        var pendingDiscounts = feesOn ? await db.Discounts.CountAsync(d => d.ApprovalStatus == ApprovalStatus.Pending, ct) : 0;
        var pendingRefunds = feesOn ? await db.Refunds.CountAsync(r => r.Status == RefundStatus.PendingApproval, ct) : 0;
        var pendingExams = await FeatureOnAsync(InstituteModules.Exams, ct)
            ? await db.Exams.CountAsync(e => e.Status == ExamStatus.PendingApproval, ct) : 0;
        var pendingLeaves = await FeatureOnAsync(InstituteModules.Leaves, ct)
            ? await db.LeaveRequests.CountAsync(l => l.Status == LeaveRequestStatus.Pending, ct) : 0;
        return new PendingApprovalsCountDto(
            pendingDiscounts, pendingRefunds, pendingExams, pendingLeaves,
            pendingDiscounts + pendingRefunds + pendingExams + pendingLeaves);
    }

    public async Task<GlobalSearchResultDto> SearchAsync(string query, CancellationToken ct = default)
    {
        var term = query?.Trim().ToLowerInvariant() ?? string.Empty;
        if (term.Length < 2) return new GlobalSearchResultDto([], [], []);

        var students = await db.Students.AsNoTracking()
            .Where(s => s.FullName.ToLower().Contains(term) || s.AdmissionNumber.ToLower().Contains(term))
            .Take(6)
            .Select(s => new SearchHitDto("Student", s.Id, s.FullName, s.AdmissionNumber, "/students"))
            .ToListAsync(ct);

        var teachers = await db.Teachers.AsNoTracking()
            .Where(t => t.FullName.ToLower().Contains(term) || t.EmployeeCode.ToLower().Contains(term))
            .Take(6)
            .Select(t => new SearchHitDto("Teacher", t.Id, t.FullName, t.EmployeeCode, "/teachers"))
            .ToListAsync(ct);

        // Invoices belong to Fees; when that's switched off they aren't offered.
        var invoices = !await FeatureOnAsync(InstituteModules.Fees, ct)
            ? []
            : await db.Invoices.AsNoTracking()
                .Include(i => i.Student)
                .Where(i => i.InvoiceNumber.ToLower().Contains(term) || i.Student.FullName.ToLower().Contains(term))
                .Take(6)
                .Select(i => new SearchHitDto("Invoice", i.Id, i.InvoiceNumber, $"{i.Student.FullName} · {i.Status}", "/fees"))
                .ToListAsync(ct);

        return new GlobalSearchResultDto(students, teachers, invoices);
    }

    public async Task<IReadOnlyList<SettingItemDto>> GetSettingsAsync(CancellationToken ct = default) =>
        await db.Settings.AsNoTracking()
            .Where(s => !s.Key.StartsWith("exam.reattempts:"))
            .OrderBy(s => s.Category).ThenBy(s => s.Key)
            .Select(s => new SettingItemDto(s.Id, s.Key, s.ValueJson, s.Category, s.Description))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<SettingItemDto>> UpdateSettingsAsync(UpdateSettingsRequest request, CancellationToken ct = default)
    {
        var keys = request.Items.Select(i => i.Key).ToList();
        var existing = await db.Settings.Where(s => keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key, ct);

        foreach (var item in request.Items)
        {
            if (existing.TryGetValue(item.Key, out var s))
            {
                s.ValueJson = item.ValueJson;
            }
            else
            {
                db.Settings.Add(new Setting { Key = item.Key, ValueJson = item.ValueJson, Category = "CUSTOM" });
            }
        }

        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = currentUser.UserId,
            Action = "SETTINGS_UPDATED",
            EntityType = nameof(Setting),
            EntityId = "GLOBAL",
            NewValuesJson = JsonSerializer.Serialize(request.Items),
            IpAddress = currentUser.IpAddress,
            CorrelationId = currentUser.CorrelationId,
            OccurredAtUtc = clock.UtcNow
        });
        await db.SaveChangesAsync(ct);
        return await GetSettingsAsync(ct);
    }

    public async Task<object> BuildBackupExportAsync(CancellationToken ct = default) =>
        new
        {
            exportedAtUtc = clock.UtcNow,
            settings = await GetSettingsAsync(ct),
            counts = new
            {
                users = await db.Users.CountAsync(ct),
                students = await db.Students.CountAsync(ct),
                teachers = await db.Teachers.CountAsync(ct),
                invoices = await db.Invoices.CountAsync(ct),
                payments = await db.Payments.CountAsync(ct),
                auditLogs = await db.AuditLogs.CountAsync(ct)
            },
            academicYears = await db.AcademicYears.AsNoTracking().Select(y => new { y.Name, y.StartDate, y.EndDate, y.IsActive }).ToListAsync(ct)
        };

    private static (DateOnly Start, DateOnly End) ResolveRange(string preset, DateOnly? fromDate, DateOnly? toDate, DateOnly yearStart, DateOnly yearEnd, DateOnly today)
    {
        return (preset?.ToLowerInvariant()) switch
        {
            "today" => (today, today),
            "thisweek" => (today.AddDays(-6), today),
            "thismonth" => (new DateOnly(today.Year, today.Month, 1), today),
            "thisyear" => (new DateOnly(today.Year, 1, 1), today),
            "custom" when fromDate.HasValue && toDate.HasValue => (fromDate.Value, toDate.Value),
            _ => (yearStart, yearEnd)
        };
    }
}
