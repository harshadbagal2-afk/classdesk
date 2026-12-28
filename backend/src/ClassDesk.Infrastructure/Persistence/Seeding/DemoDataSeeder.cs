using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.Finance;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Entities.Learning;
using ClassDesk.Domain.Entities.Live;
using ClassDesk.Domain.Entities.Operations;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ExamGrader = ClassDesk.Application.Features.Exams.ExamGrader;
using OptionSnapshot = ClassDesk.Application.Features.Exams.OptionSnapshot;

namespace ClassDesk.Infrastructure.Persistence.Seeding;

/// <summary>
/// Fills both demo institutes with a full, current year of realistic activity for sales demos: more classes,
/// students, parents and teachers, a clash-free timetable, attendance since June, homework, study material
/// (real PDF files), marks, online exams, fees and payments, notices, leave requests, online classes and
/// parent–teacher meetings.
///
/// Opt-in only: runs when the API starts with <c>--Database:DemoData=Full</c>, and only on a database that still
/// holds nothing but the base demo seed from <see cref="DatabaseSeeder"/>. A database people have used is never touched.
/// Random choices use a fixed seed, and dates are worked out from today (India time).
/// </summary>
public sealed partial class DemoDataSeeder
{
    /// <summary>Audit action written once demo data is in place; the seeder never runs twice.</summary>
    public const string MarkerAction = "DEMO_DATA_ADDED";

    private static readonly TimeSpan Ist = TimeSpan.FromMinutes(330);

    private readonly AppDbContext db;
    private readonly ICurrentTenant currentTenant;
    private readonly IFileStorageService fileStorage;
    private readonly IDateTimeProvider clock;
    private readonly ILogger<DemoDataSeeder> logger;
    private readonly Random rng = new(20261228);
    private readonly Dictionary<string, byte[]> pdfCache = new();

    /// <summary>Files written during this run, so a failed run can remove them again.</summary>
    private readonly List<string> savedFiles = new();

    private DateTime nowUtc;
    private DateOnly today;
    private TimeOnly nowIstTime;
    private string passwordHash = string.Empty;
    private Dictionary<string, Guid> roleIds = new();
    private int pending;

    public DemoDataSeeder(
        AppDbContext db,
        ICurrentTenant currentTenant,
        IFileStorageService fileStorage,
        IDateTimeProvider clock,
        ILogger<DemoDataSeeder> logger)
    {
        this.db = db;
        this.currentTenant = currentTenant;
        this.fileStorage = fileStorage;
        this.clock = clock;
        this.logger = logger;
    }

    public async Task<bool> SeedAsync(CancellationToken ct = default)
    {
        nowUtc = DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc);
        var nowIst = nowUtc + Ist;
        today = DateOnly.FromDateTime(nowIst);
        nowIstTime = TimeOnly.FromDateTime(nowIst);

        // The base seed may have just run on this same context; start from a clean slate.
        db.ChangeTracker.Clear();

        Guid schoolId, coachingId;
        using (currentTenant.BeginScope(null, bypass: true))
        {
            var tenants = await db.Tenants.AsNoTracking()
                .Where(t => t.Code == "CLASSDESK" || t.Code == "BRIGHT")
                .Select(t => new { t.Id, t.Code })
                .ToListAsync(ct);
            var school = tenants.FirstOrDefault(t => t.Code == "CLASSDESK");
            var coaching = tenants.FirstOrDefault(t => t.Code == "BRIGHT");
            if (school is null || coaching is null)
            {
                logger.LogWarning("Demo data skipped: the two demo institutes (CLASSDESK and BRIGHT) were not found.");
                return false;
            }

            if (await db.AuditLogs.AnyAsync(a => a.Action == MarkerAction, ct))
            {
                logger.LogInformation("Demo data is already in this database; nothing to add.");
                return false;
            }

            var students = await db.Students.CountAsync(ct);
            var teachers = await db.Teachers.CountAsync(ct);
            var used = await db.Assignments.AnyAsync(ct) || await db.StudyMaterials.AnyAsync(ct) || await db.LiveSessions.AnyAsync(ct);
            if (students != 32 || teachers != 4 || used)
            {
                logger.LogWarning(
                    "Demo data skipped: this database has been used (found {Students} students, {Teachers} teachers). " +
                    "Demo data is only added to a fresh database. Delete the database file and start again to rebuild it.",
                    students, teachers);
                return false;
            }

            passwordHash = await db.Users.Where(u => u.Email == "admin@classdesk.school").Select(u => u.PasswordHash).FirstAsync(ct);
            roleIds = await db.Roles.ToDictionaryAsync(r => r.Code, r => r.Id, ct);
            schoolId = school.Id;
            coachingId = coaching.Id;
        }

        QuestPDF.Settings.License = LicenseType.Community;
        var watch = Stopwatch.StartNew();
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            using (currentTenant.BeginScope(schoolId, bypass: false))
                await SeedSchoolAsync(schoolId, ct);
            logger.LogInformation("Demo data: school done ({Seconds:0}s).", watch.Elapsed.TotalSeconds);

            using (currentTenant.BeginScope(coachingId, bypass: false))
                await SeedCoachingAsync(coachingId, ct);
            logger.LogInformation("Demo data: coaching institute done ({Seconds:0}s).", watch.Elapsed.TotalSeconds);

            using (currentTenant.BeginScope(null, bypass: true))
            {
                // Video calls are paid per use, so they are off by default — the demo shows them, so switch them on.
                var tenants = await db.Tenants.Where(t => t.Id == schoolId || t.Id == coachingId).ToListAsync(ct);
                foreach (var tenant in tenants)
                {
                    var saved = InstituteModules.Parse(tenant.ModuleSettings);
                    saved[InstituteModules.ParentMeetings] = true;
                    saved[InstituteModules.OnlineClasses] = true;
                    tenant.ModuleSettings = InstituteModules.Serialize(saved);
                }
                await FlushAsync(ct);
            }

            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            // The database changes are undone; remove the PDF files this run wrote too.
            foreach (var key in savedFiles)
            {
                try { await fileStorage.DeleteAsync(key, CancellationToken.None); }
                catch (Exception ex) { logger.LogWarning(ex, "Could not remove demo file {Key}.", key); }
            }
            throw;
        }
        finally
        {
            db.ChangeTracker.Clear();
            db.ChangeTracker.AutoDetectChangesEnabled = true;
        }

        logger.LogInformation("Demo data added for both institutes in {Seconds:0.0}s.", watch.Elapsed.TotalSeconds);
        return true;
    }

    // ───────────────────────── Working state ─────────────────────────

    private sealed class TenantCtx
    {
        public Guid TenantId;
        public bool IsSchool;
        public string InstituteName = string.Empty;
        public Guid YearId;
        public Guid AdminUserId;
        public string AdminName = string.Empty;
        public Guid AccountantUserId;
        public DateOnly AttendanceFrom;
        public DateOnly SyllabusEnd;
        public Func<DateOnly, bool> IsWorkingDay = _ => false;
        public readonly List<DateOnly> WorkingDays = new();
        public readonly Dictionary<string, Guid> SubjectIds = new();
        public readonly Dictionary<string, string> SubjectNames = new();
        public readonly List<Sec> Sections = new();
        public readonly List<Tch> Teachers = new();
        public readonly List<Stu> Students = new();
        public readonly List<(Guid UserId, string Name)> ParentUsers = new();
        public readonly Dictionary<(Guid SectionId, string Subject), Tch> TeacherOf = new();
        public readonly Dictionary<(Sec Section, int Day, int Period), Lesson> Grid = new();
        public readonly Dictionary<(Sec Section, int Day, int Period), TimetableSlot> SlotAt = new();
        public readonly Dictionary<string, Guid> ExamTypeIds = new();
        public readonly List<(string Code, decimal Min)> Bands = new();
        public readonly Dictionary<string, Guid> FeeHeadIds = new();
        public readonly List<LeaveRequest> ApprovedLeaves = new();
        public readonly Dictionary<(Guid ExamType, Guid Student, Guid Subject), MarkEntry> Marks = new();
        public readonly List<(Guid StudentId, Discount Discount)> AppliedDiscounts = new();
        public readonly Dictionary<(Guid StudentId, string Label), DateOnly> PaidOn = new();
        public (TimeOnly Start, TimeOnly End)[] PeriodTimes = [];
        public long NextInvoice;
        public long NextReceipt;
        public string InvoicePrefix = string.Empty;
        public string ReceiptPrefix = string.Empty;
    }

    private sealed class Sec
    {
        public Guid Id;
        public Guid ClassRoomId;
        public int Grade;
        public string ClassName = string.Empty;
        public string Name = string.Empty;
        public string Label = string.Empty;
        public string Room = string.Empty;
        public string Track = string.Empty;
        public bool Morning;
        public Tch ClassTeacher = null!;
        public readonly List<Stu> Students = new();
        public readonly List<string> Subjects = new();
    }

    private sealed class Tch
    {
        public Guid Id;
        public Guid UserId;
        public string Name = string.Empty;
    }

    private sealed class Stu
    {
        public Guid Id;
        public Guid UserId;
        public string Name = string.Empty;
        public Gender Gender;
        public Sec Section = null!;
        public readonly List<(Guid UserId, string Name)> Parents = new();
        public double Ability = 65;
        public double AttendRate = 0.94;
        public double LateRate = 0.02;
        public int PayStyle;
        public PaymentMode PayMode = PaymentMode.Upi;
        public bool EarlyPayer;
        public readonly Dictionary<string, double> Affinity = new();

        /// <summary>A demo sign-in with a story: results stay close to their level instead of swinging test to test.</summary>
        public bool Showcase;

        public double SkillIn(string subject) => Ability + Affinity.GetValueOrDefault(subject);

        /// <summary>Marks a strong demo student: no weak subjects, and steady results.</summary>
        public void MakeShowcase(Random rng)
        {
            Showcase = true;
            foreach (var subject in Affinity.Keys.ToList()) Affinity[subject] = rng.Next(0, 6);
        }
    }

    private sealed record Lesson(Sec Section, string Subject, Tch Teacher);

    // ───────────────────────── Basics ─────────────────────────

    private void Add(object entity)
    {
        db.Add(entity);
        pending++;
    }

    private async Task FlushIfBigAsync(CancellationToken ct)
    {
        if (pending >= 3000) await FlushAsync(ct);
    }

    private async Task FlushAsync(CancellationToken ct)
    {
        db.ChangeTracker.DetectChanges();
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        pending = 0;
    }

    private bool Chance(double p) => rng.NextDouble() < p;
    private int Between(int minInclusive, int maxInclusive) => rng.Next(minInclusive, maxInclusive + 1);
    private T Pick<T>(IReadOnlyList<T> items) => items[rng.Next(items.Count)];

    private double Gaussian(double mean, double sd)
    {
        var u1 = 1.0 - rng.NextDouble();
        var u2 = rng.NextDouble();
        return mean + sd * Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    private List<T> Shuffled<T>(IEnumerable<T> items)
    {
        var list = items.ToList();
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }

    private string RandomToken(int length)
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        return new string(Enumerable.Range(0, length).Select(_ => chars[rng.Next(chars.Length)]).ToArray());
    }

    private string RandomDigits(int length) => new(Enumerable.Range(0, length).Select(i => (char)('0' + (i == 0 ? rng.Next(1, 10) : rng.Next(10)))).ToArray());

    /// <summary>India date and time → UTC.</summary>
    private static DateTime At(DateOnly day, int hour, int minute = 0) =>
        DateTime.SpecifyKind(day.ToDateTime(new TimeOnly(hour, minute)) - Ist, DateTimeKind.Utc);

    private static DateTime At(DateOnly day, TimeOnly time) =>
        DateTime.SpecifyKind(day.ToDateTime(time) - Ist, DateTimeKind.Utc);

    private DateTime AtRandom(DateOnly day, int fromHour, int toHour) => At(day, fromHour).AddMinutes(rng.Next(Math.Max(1, (toHour - fromHour) * 60)));

    private DateTime NotAfterNow(DateTime utc, int minutesBefore = 3) => utc < nowUtc ? utc : nowUtc.AddMinutes(-minutesBefore - rng.Next(0, 40));

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    private static DateOnly NextDay(DateOnly from, DayOfWeek day)
    {
        var d = from.AddDays(1);
        while (d.DayOfWeek != day) d = d.AddDays(1);
        return d;
    }

    private static DateOnly LastDay(DateOnly from, DayOfWeek day)
    {
        var d = from;
        while (d.DayOfWeek != day) d = d.AddDays(-1);
        return d;
    }

    private static DateOnly ShiftToWorkingDay(TenantCtx t, DateOnly d, int direction = 1)
    {
        for (var i = 0; i < 30 && !t.IsWorkingDay(d); i++) d = d.AddDays(direction);
        return d;
    }

    private static int DayIndex(DayOfWeek day) => day == DayOfWeek.Sunday ? 6 : (int)day - 1;
    private static DayOfWeek DayOf(int index) => index == 6 ? DayOfWeek.Sunday : (DayOfWeek)(index + 1);

    private static readonly (DateOnly From, DateOnly To, string Name)[] SchoolHolidays =
    [
        (new(2026, 8, 15), new(2026, 8, 15), "Independence Day"),
        (new(2026, 8, 28), new(2026, 8, 28), "Raksha Bandhan"),
        (new(2026, 9, 4), new(2026, 9, 4), "Janmashtami"),
        (new(2026, 9, 14), new(2026, 9, 14), "Ganesh Chaturthi"),
        (new(2026, 9, 25), new(2026, 9, 25), "Anant Chaturdashi"),
        (new(2026, 10, 2), new(2026, 10, 2), "Gandhi Jayanti"),
        (new(2026, 10, 20), new(2026, 10, 20), "Dussehra"),
        (new(2026, 11, 5), new(2026, 11, 14), "Diwali vacation"),
        (new(2026, 11, 24), new(2026, 11, 24), "Guru Nanak Jayanti"),
        (new(2026, 12, 25), new(2026, 12, 25), "Christmas"),
        (new(2027, 1, 14), new(2027, 1, 14), "Makar Sankranti"),
        (new(2027, 1, 26), new(2027, 1, 26), "Republic Day"),
        (new(2027, 2, 19), new(2027, 2, 19), "Chhatrapati Shivaji Maharaj Jayanti"),
        (new(2027, 3, 6), new(2027, 3, 6), "Maha Shivratri"),
        (new(2027, 3, 23), new(2027, 3, 23), "Holi"),
        (new(2027, 3, 26), new(2027, 3, 26), "Good Friday"),
    ];

    private static readonly (DateOnly From, DateOnly To, string Name)[] CoachingHolidays =
    [
        (new(2026, 8, 15), new(2026, 8, 15), "Independence Day"),
        (new(2026, 9, 14), new(2026, 9, 14), "Ganesh Chaturthi"),
        (new(2026, 10, 2), new(2026, 10, 2), "Gandhi Jayanti"),
        (new(2026, 10, 20), new(2026, 10, 20), "Dussehra"),
        (new(2026, 11, 6), new(2026, 11, 11), "Diwali break"),
        (new(2026, 12, 25), new(2026, 12, 25), "Christmas"),
        (new(2027, 1, 26), new(2027, 1, 26), "Republic Day"),
    ];

    private static bool InRanges((DateOnly From, DateOnly To, string Name)[] ranges, DateOnly d) =>
        ranges.Any(h => d >= h.From && d <= h.To);

    private void BuildWorkingDays(TenantCtx t)
    {
        t.WorkingDays.Clear();
        for (var d = t.AttendanceFrom; d <= today; d = d.AddDays(1))
            if (t.IsWorkingDay(d)) t.WorkingDays.Add(d);
    }

    // ───────────────────────── Clearing the base seed's sample activity ─────────────────────────

    /// <summary>
    /// The base seed adds a few sample rows (5 days of attendance, one fee instalment, a broken sample exam …)
    /// dated around the day it ran. They are replaced with a full year, so remove them first.
    /// Runs inside the institute's scope, so only that institute's rows are touched.
    /// </summary>
    private async Task ClearBaseActivityAsync(TenantCtx t, CancellationToken ct)
    {
        var sessionIds = await db.AttendanceSessions.Select(s => s.Id).ToListAsync(ct);
        await db.AttendanceRecords.Where(r => sessionIds.Contains(r.SessionId)).ExecuteDeleteAsync(ct);
        await db.AttendanceSessions.ExecuteDeleteAsync(ct);
        await db.TimetableSubstitutions.ExecuteDeleteAsync(ct);
        await db.TimetableSlots.ExecuteDeleteAsync(ct);
        await db.TeacherSubjectAssignments.Where(a => a.AcademicYearId == t.YearId).ExecuteDeleteAsync(ct);
        await db.MarkEntries.ExecuteDeleteAsync(ct);

        var examIds = await db.Exams.Select(e => e.Id).ToListAsync(ct);
        await db.ExamQuestions.Where(q => examIds.Contains(q.ExamId)).ExecuteDeleteAsync(ct);
        await db.Exams.ExecuteDeleteAsync(ct);

        var invoiceIds = await db.Invoices.Select(i => i.Id).ToListAsync(ct);
        var paymentIds = await db.Payments.Select(p => p.Id).ToListAsync(ct);
        await db.InvoiceItems.Where(i => invoiceIds.Contains(i.InvoiceId)).ExecuteDeleteAsync(ct);
        await db.PaymentAllocations.Where(a => paymentIds.Contains(a.PaymentId)).ExecuteDeleteAsync(ct);
        await db.Receipts.ExecuteDeleteAsync(ct);
        await db.Refunds.ExecuteDeleteAsync(ct);
        await db.Payments.ExecuteDeleteAsync(ct);
        await db.Invoices.ExecuteDeleteAsync(ct);
        await db.Discounts.ExecuteDeleteAsync(ct);

        var structureIds = await db.FeeStructures.Select(f => f.Id).ToListAsync(ct);
        await db.FeeInstalments.Where(i => structureIds.Contains(i.FeeStructureId)).ExecuteDeleteAsync(ct);
        await db.FeeStructures.ExecuteDeleteAsync(ct);
        await db.CalendarEvents.ExecuteDeleteAsync(ct);
    }

    private async Task LoadBandsAsync(TenantCtx t, CancellationToken ct)
    {
        var scaleId = await db.GradeScales.Where(s => s.IsDefault).Select(s => s.Id).FirstAsync(ct);
        var bands = await db.GradeBands.Where(b => b.GradeScaleId == scaleId).Select(b => new { b.Code, b.MinPercent }).ToListAsync(ct);
        t.Bands.AddRange(bands.OrderByDescending(b => b.MinPercent).Select(b => (b.Code, b.MinPercent)));
    }

    private static string GradeFor(TenantCtx t, decimal obtained, decimal max)
    {
        var pct = max <= 0 ? 0 : Math.Round(obtained * 100m / max, 2);
        foreach (var (code, min) in t.Bands)
            if (pct >= min) return code;
        return t.Bands.Count > 0 ? t.Bands[^1].Code : "F";
    }

    // ───────────────────────── People ─────────────────────────

    private User NewUser(Guid tenantId, string fullName, string email, string phone, string roleCode, DateTime createdUtc)
    {
        var user = new User
        {
            TenantId = tenantId,
            FullName = fullName,
            Email = email.ToLowerInvariant(),
            Phone = phone,
            PasswordHash = passwordHash,
            MustChangePassword = false,
            IsActive = true,
            PreferredLanguage = "en",
            CreatedAtUtc = createdUtc
        };
        user.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = roleIds[roleCode], AssignedAtUtc = createdUtc });
        Add(user);
        return user;
    }

    private DemoContent.NamePool PickPool()
    {
        var r = rng.NextDouble();
        return r < 0.08 ? DemoContent.Muslim : r < 0.12 ? DemoContent.Christian : DemoContent.General;
    }

    private DateOnly RandomDate(DateOnly from, DateOnly to) => from.AddDays(rng.Next(to.DayNumber - from.DayNumber + 1));

    // ───────────────────────── Timetable ─────────────────────────

    /// <summary>
    /// Fits every lesson into the week: a section has one lesson at a time, a teacher teaches one section at a
    /// time, and a subject comes at most <paramref name="maxPerDay"/> times a day in a section.
    /// Lessons are first dealt out so each subject is spread over the week; clashes are then repaired by swapping
    /// two periods of the same section. This works even when every period of the week is filled.
    /// </summary>
    private Dictionary<(Sec Section, int Day, int Period), Lesson> BuildTimetable(
        IReadOnlyList<Lesson> lessons, int days, int periods, Func<string, int> maxPerDay)
    {
        var slots = days * periods;
        var sections = lessons.Select(l => l.Section).Distinct().ToList();
        for (var restart = 0; restart < 20; restart++)
        {
            var cells = new Dictionary<Sec, Lesson?[]>();
            foreach (var sec in sections)
            {
                var mine = lessons.Where(l => l.Section == sec).ToList();
                if (mine.Count > slots)
                    throw new InvalidOperationException($"Section {sec.Label} has {mine.Count} lessons but only {slots} periods.");

                // Consecutive lessons of a subject land on different days.
                var dayOrder = Shuffled(Enumerable.Range(0, days));
                var slotOrder = Shuffled(Enumerable.Range(0, periods)).SelectMany(p => dayOrder.Select(d => d * periods + p)).ToList();
                var dealt = Shuffled(mine.GroupBy(l => l.Subject)).SelectMany(g => g).ToList();
                var row = new Lesson?[slots];
                for (var i = 0; i < dealt.Count; i++) row[slotOrder[i]] = dealt[i];
                cells[sec] = row;
            }

            var teacherAt = new Dictionary<(Tch, int), int>();
            var subjectOnDay = new Dictionary<(Sec, string, int), int>();

            // Adds (+1) or removes (−1) a lesson and returns how much the number of clashes changed.
            int Change(Sec sec, int slot, Lesson? lesson, int delta)
            {
                if (lesson is null) return 0;
                var tk = (lesson.Teacher, slot);
                var tc = teacherAt.GetValueOrDefault(tk);
                var sk = (sec, lesson.Subject, slot / periods);
                var sc = subjectOnDay.GetValueOrDefault(sk);
                var cap = maxPerDay(lesson.Subject);
                var before = Math.Max(0, tc - 1) + Math.Max(0, sc - cap);
                teacherAt[tk] = tc + delta;
                subjectOnDay[sk] = sc + delta;
                return Math.Max(0, tc + delta - 1) + Math.Max(0, sc + delta - cap) - before;
            }

            int Swap(Sec sec, int a, int b)
            {
                var row = cells[sec];
                var (la, lb) = (row[a], row[b]);
                var d = Change(sec, a, la, -1) + Change(sec, b, lb, -1);
                (row[a], row[b]) = (lb, la);
                return d + Change(sec, a, lb, 1) + Change(sec, b, la, 1);
            }

            var cost = 0;
            foreach (var (sec, row) in cells)
                for (var s = 0; s < slots; s++)
                    cost += Change(sec, s, row[s], 1);

            for (var step = 0; step < 50_000 && cost > 0; step++)
            {
                var clashes = new List<(Sec Sec, int Slot)>();
                foreach (var (sec, row) in cells)
                    for (var s = 0; s < slots; s++)
                        if (row[s] is { } l && (teacherAt[(l.Teacher, s)] > 1 || subjectOnDay[(sec, l.Subject, s / periods)] > maxPerDay(l.Subject)))
                            clashes.Add((sec, s));
                var (cs, ca) = Pick(clashes);

                var bestDelta = int.MaxValue;
                var best = new List<int>();
                for (var b = 0; b < slots; b++)
                {
                    if (b == ca) continue;
                    var d = Swap(cs, ca, b);
                    Swap(cs, ca, b); // undo
                    if (d < bestDelta)
                    {
                        bestDelta = d;
                        best.Clear();
                    }
                    if (d == bestDelta) best.Add(b);
                }

                // Mostly take the best swap; sometimes a random one, to get out of dead ends.
                var target = bestDelta > 0 && Chance(0.2) ? rng.Next(slots) : Pick(best);
                if (target != ca) cost += Swap(cs, ca, target);
            }

            if (cost != 0) continue;
            var grid = new Dictionary<(Sec Section, int Day, int Period), Lesson>();
            foreach (var (sec, row) in cells)
                for (var s = 0; s < slots; s++)
                    if (row[s] is { } l)
                        grid[(sec, s / periods, s % periods)] = l;
            return grid;
        }

        throw new InvalidOperationException("Could not build a clash-free timetable for the demo data.");
    }

    private void AddTimetableSlots(TenantCtx t, Dictionary<(Sec Section, int Day, int Period), Lesson> grid, Func<Sec, int, (TimeOnly Start, TimeOnly End)> timeOf, Func<Lesson, string?> roomOf)
    {
        foreach (var ((sec, day, period), lesson) in grid.OrderBy(g => g.Key.Section.Label).ThenBy(g => g.Key.Day).ThenBy(g => g.Key.Period))
        {
            var (start, end) = timeOf(sec, period);
            var slot = new TimetableSlot
            {
                TenantId = t.TenantId,
                AcademicYearId = t.YearId,
                SectionId = sec.Id,
                SubjectId = t.SubjectIds[lesson.Subject],
                TeacherId = lesson.Teacher.Id,
                DayOfWeek = DayOf(day),
                PeriodNumber = period + 1,
                StartTime = start,
                EndTime = end,
                Room = roomOf(lesson),
                CreatedAtUtc = At(new DateOnly(2026, 6, 8), 11)
            };
            Add(slot);
            t.Grid[(sec, day, period)] = lesson;
            t.SlotAt[(sec, day, period)] = slot;
        }
    }

    // ───────────────────────── Attendance ─────────────────────────

    private LeaveRequest? ApprovedLeaveOn(TenantCtx t, Stu st, DateOnly day) =>
        t.ApprovedLeaves.FirstOrDefault(l => l.StudentId == st.Id && l.FromDate <= day && l.ToDate >= day);

    private const double AbsentAgain = 0.45;

    /// <summary>Daily attendance for every working day, marked by the class teacher. Absences come in short runs.</summary>
    private async Task SeedDailyAttendanceAsync(TenantCtx t, Func<Sec, DateOnly, bool> skip, Func<Sec, TimeOnly> markTime, CancellationToken ct)
    {
        var absentYesterday = new HashSet<Guid>();
        var holidays = t.IsSchool ? SchoolHolidays : CoachingHolidays;
        foreach (var day in t.WorkingDays)
        {
            var nearHoliday = InRanges(holidays, day.AddDays(-1)) || InRanges(holidays, day.AddDays(1)) ||
                              InRanges(holidays, day.AddDays(-3)) && day.DayOfWeek == DayOfWeek.Monday;
            var extra = (day.Month == 7 ? 0.02 : 0) + (nearHoliday ? 0.03 : 0);
            var absentToday = new HashSet<Guid>();

            foreach (var sec in t.Sections)
            {
                if (skip(sec, day)) continue;
                var markedAt = At(day, markTime(sec)).AddMinutes(rng.Next(0, 20));
                if (markedAt > nowUtc) continue;

                var session = new AttendanceSession
                {
                    TenantId = t.TenantId,
                    AcademicYearId = t.YearId,
                    SectionId = sec.Id,
                    MarkedByTeacherId = sec.ClassTeacher.Id,
                    Mode = AttendanceMode.Daily,
                    AttendanceDate = day,
                    LockedAtUtc = markedAt.AddHours(24),
                    CreatedAtUtc = markedAt
                };
                Add(session);

                foreach (var st in sec.Students)
                {
                    var leave = ApprovedLeaveOn(t, st, day);
                    var status = AttendanceStatus.Present;
                    string? remarks = null;
                    if (leave is not null)
                    {
                        status = AttendanceStatus.Leave;
                        remarks = "Approved leave";
                    }
                    else
                    {
                        // Absences come in short runs: after an absent day there's a 45% chance of another. The chance
                        // after a present day is lowered to make up for it, so over the year each student is absent
                        // about as often as their target rate (otherwise a 90% student would end up near 85%).
                        var target = Math.Clamp(1 - st.AttendRate + extra, 0.003, 0.5);
                        var pAbsent = absentYesterday.Contains(st.Id) ? AbsentAgain : target * (1 - AbsentAgain) / (1 - target);
                        var r = rng.NextDouble();
                        if (r < pAbsent) status = AttendanceStatus.Absent;
                        else if (r < pAbsent + st.LateRate) status = AttendanceStatus.Late;
                    }

                    if (status == AttendanceStatus.Absent) absentToday.Add(st.Id);
                    Add(new AttendanceRecord
                    {
                        SessionId = session.Id,
                        StudentId = st.Id,
                        Status = status,
                        Remarks = remarks,
                        MarkedViaLeaveId = leave?.Id,
                        CreatedAtUtc = markedAt
                    });
                }
            }

            absentYesterday = absentToday;
            await FlushIfBigAsync(ct);
        }
    }

    // ───────────────────────── Leave requests ─────────────────────────

    private LeaveRequest AddLeave(TenantCtx t, Stu st, DateOnly from, DateOnly to, string reason, LeaveRequestStatus status, DateTime requestedAt,
        string? reviewNote = null, bool? fromParent = null)
    {
        var byParent = st.Parents.Count > 0 && (fromParent ?? Chance(0.75));
        var leave = new LeaveRequest
        {
            TenantId = t.TenantId,
            StudentId = st.Id,
            RequestedByUserId = byParent ? st.Parents[0].UserId : st.UserId,
            FromDate = from,
            ToDate = to,
            Reason = reason,
            Status = status,
            CreatedAtUtc = NotAfterNow(requestedAt, 30)
        };

        if (status is LeaveRequestStatus.Approved or LeaveRequestStatus.Rejected)
        {
            // Teachers answer during the day: a request sent late in the evening is answered the next morning.
            var reviewed = leave.CreatedAtUtc.AddHours(Between(1, 8)).AddMinutes(rng.Next(0, 50));
            var local = reviewed + Ist;
            if (local.TimeOfDay > new TimeSpan(21, 0, 0))
                reviewed = At(DateOnly.FromDateTime(local).AddDays(1), 7, 40).AddMinutes(rng.Next(0, 90));
            else if (local.TimeOfDay < new TimeSpan(7, 30, 0))
                reviewed = At(DateOnly.FromDateTime(local), 7, 40).AddMinutes(rng.Next(0, 90));
            reviewed = NotAfterNow(reviewed, 10);
            leave.ReviewedByUserId = st.Section.ClassTeacher.UserId;
            leave.ReviewedAtUtc = reviewed;
            leave.ReviewNote = reviewNote;
            Notify(t, st.UserId, $"Leave Request {status}", $"Your leave from {from:yyyy-MM-dd} to {to:yyyy-MM-dd} was {status}.", reviewed);
            Audit(t, st.Section.ClassTeacher.UserId, status == LeaveRequestStatus.Approved ? "LEAVE_APPROVED" : "LEAVE_REJECTED",
                nameof(LeaveRequest), leave.Id, new { leave.StudentId, leave.FromDate, leave.ToDate, Status = status.ToString() }, reviewed);
        }

        Add(leave);
        if (status == LeaveRequestStatus.Approved) t.ApprovedLeaves.Add(leave);
        return leave;
    }

    private static readonly string[] SickReasons =
    [
        "Fever and cold", "Viral fever. The doctor advised two days' rest.", "Stomach infection", "Throat infection and cough",
        "Eye infection (conjunctivitis)", "Severe headache and fever"
    ];

    /// <summary>A wedding or family function: the only kind of leave a teacher might turn down.</summary>
    private static bool IsOptionalTrip(string reason) =>
        reason.Contains("wedding", StringComparison.OrdinalIgnoreCase) || reason.Contains("function", StringComparison.OrdinalIgnoreCase);

    private static readonly string[] FamilyReasons =
    [
        "Family wedding in Nashik", "Going to our native place for a family function", "Cousin's wedding in Kolhapur",
        "Grandmother is unwell; travelling to Satara", "Dental appointment", "Family emergency; travelling to Nagpur"
    ];

    // ───────────────────────── Chapters ─────────────────────────

    private static string[] ChaptersFor(TenantCtx t, Sec sec, string subject)
    {
        if (subject == "HINDI") return DemoContent.HindiTopics;
        if (subject == "MAR") return DemoContent.MarathiTopics;
        if (!t.IsSchool && subject == "MATH" && sec.Grade >= 11) return DemoContent.CoachingMath[sec.Grade];
        return DemoContent.Chapters.TryGetValue(subject, out var byGrade) && byGrade.TryGetValue(sec.Grade, out var list) ? list : [];
    }

    /// <summary>The chapter being taught on a date (the syllabus is spread evenly over the year).</summary>
    private static int ChapterIndexAt(TenantCtx t, int count, DateOnly date)
    {
        if (count == 0) return 0;
        var span = Math.Max(1, t.SyllabusEnd.DayNumber - t.AttendanceFrom.DayNumber);
        var p = Math.Clamp((date.DayNumber - t.AttendanceFrom.DayNumber) / (double)span, 0, 0.999);
        return Math.Clamp((int)(p * count), 0, count - 1);
    }

    private static string Slug(string text)
    {
        var chars = text.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars);
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return slug.Trim('-');
    }

    // ───────────────────────── Homework ─────────────────────────

    private sealed record HomeworkPlan(string Subject, int Count, decimal? MaxMarks);

    private async Task SeedHomeworkAsync(TenantCtx t, Func<Sec, IEnumerable<HomeworkPlan>> plans, CancellationToken ct)
    {
        foreach (var sec in t.Sections)
        {
            foreach (var plan in plans(sec))
            {
                if (!t.TeacherOf.TryGetValue((sec.Id, plan.Subject), out var teacher)) continue;
                var usedTitles = new HashSet<string>();
                for (var k = 0; k < plan.Count; k++)
                {
                    var offset = -36 + (int)Math.Round((k + 0.2 + rng.NextDouble() * 0.6) * 44.0 / plan.Count);
                    var due = ShiftToWorkingDay(t, today.AddDays(offset));
                    var created = ShiftToWorkingDay(t, due.AddDays(-Between(2, 5)), -1);
                    var createdAt = AtRandom(created, 13, 18);
                    if (createdAt > nowUtc) createdAt = nowUtc.AddHours(-Between(1, 3));

                    var (title, description) = HomeworkText(t, sec, plan.Subject, due, k);
                    if (!usedTitles.Add(title)) title = $"{title} (part 2)";

                    var assignment = new Assignment
                    {
                        TenantId = t.TenantId,
                        AcademicYearId = t.YearId,
                        SectionId = sec.Id,
                        SubjectId = t.SubjectIds[plan.Subject],
                        TeacherId = teacher.Id,
                        Title = title,
                        Description = description,
                        DueAtUtc = At(due, 21),
                        MaxMarks = plan.MaxMarks,
                        CreatedAtUtc = createdAt
                    };
                    Add(assignment);

                    var recent = createdAt > nowUtc.AddDays(-21);
                    if (recent)
                    {
                        foreach (var st in sec.Students)
                            Notify(t, st.UserId, $"New Homework: {title}", $"Due {assignment.DueAtUtc:yyyy-MM-dd HH:mm} UTC.", createdAt.AddMinutes(1), $"hw-new:{assignment.Id}:{st.UserId}");
                    }
                    if (k == plan.Count - 1 && createdAt > nowUtc.AddDays(-10))
                        Audit(t, teacher.UserId, "HOMEWORK_CREATED", nameof(Assignment), assignment.Id, new { assignment.Title, Section = sec.Label, assignment.DueAtUtc }, createdAt);

                    SeedSubmissions(t, sec, assignment, plan.Subject, teacher);
                }
            }
            await FlushIfBigAsync(ct);
        }
    }

    private (string Title, string Description) HomeworkText(TenantCtx t, Sec sec, string subject, DateOnly due, int k)
    {
        var chapters = ChaptersFor(t, sec, subject);
        var idx = Math.Clamp(ChapterIndexAt(t, chapters.Length, due), 0, Math.Max(0, chapters.Length - 1));
        var chapter = chapters.Length > 0 ? chapters[idx] : "Revision";

        if (!t.IsSchool)
        {
            var dpp = 1 + (int)((due.DayNumber - t.AttendanceFrom.DayNumber) / 7.0);
            return ($"DPP {dpp}: {chapter}",
                $"Daily practice problems on {chapter}: 15 questions (10 single-correct, 5 numerical). Write full solutions and upload a photo or type your final answers.");
        }

        switch (subject)
        {
            case "MATH":
                return k % 2 == 0
                    ? ($"{chapter}: Exercise {idx + 1}.{Between(1, 4)}", "Solve all the questions of this exercise in your notebook. Show every step.")
                    : ($"{chapter}: practice worksheet", $"Solve the 15-question worksheet on {chapter}. Questions 11 to 15 are challenge questions.");
            case "SCI":
                return (k % 3) switch
                {
                    0 => ($"{chapter}: back exercise", $"Answer all the questions at the end of the chapter '{chapter}' in your notebook."),
                    1 => ($"{chapter}: diagram practice", $"Draw and label the important diagrams from '{chapter}'. Use a pencil and keep the labels neat."),
                    _ => ($"{chapter}: worksheet", $"Complete the worksheet on '{chapter}' given in class. Show the working for numerical questions."),
                };
            case "ENG":
                if (k % 2 == 0)
                {
                    var w = DemoContent.EnglishWriting[(k + sec.Grade + (sec.Name == "B" ? 3 : 0)) % DemoContent.EnglishWriting.Length];
                    return (w.Title, w.Description);
                }
                return ($"{chapter}: question answers", $"Answer the 'Thinking about the text' questions for '{chapter}' in your notebook.");
            case "HINDI":
                {
                    var h = DemoContent.HindiHomework[(k + sec.Grade) % DemoContent.HindiHomework.Length];
                    return (h.Title, h.Description);
                }
            case "MAR":
                {
                    var m = DemoContent.MarathiHomework[(k + sec.Grade + 2) % DemoContent.MarathiHomework.Length];
                    return (m.Title, m.Description);
                }
            case "HIST":
                return k % 2 == 0
                    ? ($"{chapter}: question answers", $"Answer the textbook questions for '{chapter}'. Write 60–80 words for long answers.")
                    : ($"{chapter}: timeline", $"Make a timeline of the main events in '{chapter}' on an A4 sheet.");
            case "GEO":
                return k % 2 == 0
                    ? ($"{chapter}: map work", $"Mark the places and features from '{chapter}' on an outline map.")
                    : ($"{chapter}: question answers", $"Answer the textbook questions for '{chapter}'.");
            case "COMP":
                return ($"{chapter}: practical", $"Do the practical activity for '{chapter}' and write the steps you followed in your practical file.");
            default:
                return ($"{chapter}: practice", $"Practise the questions on {chapter}.");
        }
    }

    private void SeedSubmissions(TenantCtx t, Sec sec, Assignment a, string subject, Tch teacher)
    {
        var isPast = a.DueAtUtc < nowUtc;
        var window = Math.Max(1, (a.DueAtUtc - a.CreatedAtUtc).TotalMinutes);
        var elapsed = Math.Clamp((nowUtc - a.CreatedAtUtc).TotalMinutes / window, 0, 1);
        var gradedCount = 0;

        foreach (var st in sec.Students)
        {
            // Most students hand in close to the deadline, so few have submitted homework that isn't due yet.
            var pSubmit = isPast
                ? Math.Clamp(0.55 + st.SkillIn(subject) / 260.0, 0.55, 0.97)
                : st.Showcase ? 0.9 * elapsed : 0.65 * elapsed * elapsed;
            if (!Chance(pSubmit)) continue;

            var late = isPast && Chance(0.07);
            DateTime submittedAt;
            if (late) submittedAt = a.DueAtUtc.AddMinutes(rng.Next(30, 60 * 30));
            else
            {
                var latest = Min(a.DueAtUtc.AddMinutes(-10), nowUtc.AddMinutes(-5));
                var span = Math.Max(30, (latest - a.CreatedAtUtc).TotalMinutes);
                submittedAt = a.CreatedAtUtc.AddMinutes(Math.Min(span, 60 + rng.NextDouble() * span));
            }
            submittedAt = NotAfterNow(submittedAt, 2);
            if (submittedAt <= a.CreatedAtUtc) submittedAt = a.CreatedAtUtc.AddMinutes(20);
            if (submittedAt > nowUtc) continue;

            var answer = subject switch
            {
                "HINDI" => Pick(DemoContent.HindiAnswers),
                "MAR" => Pick(DemoContent.MarathiAnswers),
                _ => Pick(DemoContent.AnswerTexts),
            };
            var submission = new Submission
            {
                AssignmentId = a.Id,
                StudentId = st.Id,
                AnswerText = answer,
                SubmittedAtUtc = submittedAt,
                Status = submittedAt > a.DueAtUtc ? SubmissionStatus.Late : SubmissionStatus.Submitted,
                CreatedAtUtc = submittedAt
            };

            var gradedAt = Max(a.DueAtUtc, submittedAt).AddHours(Between(14, 70));
            var oldEnough = a.DueAtUtc < nowUtc.AddDays(-5);
            if (isPast && gradedAt < nowUtc && Chance(oldEnough ? 0.97 : 0.6))
            {
                submission.Status = SubmissionStatus.Graded;
                submission.GradedAtUtc = gradedAt;
                if (a.MaxMarks is decimal max)
                {
                    var fraction = Math.Clamp(Gaussian(st.SkillIn(subject) / 100.0 + 0.1, 0.12), 0.35, 1.0);
                    submission.MarksObtained = Math.Round(max * (decimal)fraction, 0, MidpointRounding.AwayFromZero);
                }
                submission.Feedback = Chance(0.7) ? Pick(DemoContent.Feedback) : null;
                if (gradedAt > nowUtc.AddDays(-21))
                    Notify(t, st.UserId, $"Homework Graded: {a.Title}",
                        $"Your submission has been graded{(submission.MarksObtained.HasValue ? $" ({submission.MarksObtained}/{a.MaxMarks})" : "")}.", gradedAt);
                if (gradedCount++ == 0 && gradedAt > nowUtc.AddDays(-12))
                    Audit(t, teacher.UserId, "HOMEWORK_GRADED", nameof(Submission), submission.Id, new { submission.MarksObtained, submission.Feedback }, gradedAt);
            }

            Add(submission);
        }
    }

    // ───────────────────────── Study material ─────────────────────────

    private async Task<StudyMaterial> AddPdfMaterialAsync(TenantCtx t, Sec sec, string subject, Tch teacher, string chapter, DateTime createdAt, bool allowDownload,
        CancellationToken ct, string? title = null)
    {
        var key = $"{t.InstituteName}|{sec.Grade}|{subject}|{chapter}";
        if (!pdfCache.TryGetValue(key, out var bytes))
        {
            var sections = DemoContent.ChapterNotes.TryGetValue(chapter, out var specific) ? specific : DemoContent.GenericNotes(chapter);
            var gradeLabel = t.IsSchool ? $"Grade {sec.Grade}" : sec.ClassName;
            bytes = BuildNotesPdf(t.InstituteName, $"{chapter}", $"{t.SubjectNames[subject]} · {gradeLabel} · Chapter notes", teacher.Name, sections);
            pdfCache[key] = bytes;
        }

        var fileName = $"{Slug(chapter)}-notes.pdf";
        await using var stream = new MemoryStream(bytes);
        var storageKey = await fileStorage.SaveAsync(stream, fileName, "application/pdf", ct);
        savedFiles.Add(storageKey);
        var attachment = new Attachment
        {
            TenantId = t.TenantId,
            OriginalFileName = fileName,
            StorageKey = storageKey,
            ContentType = "application/pdf",
            SizeBytes = bytes.Length,
            ChecksumSha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
            UploadedByUserId = teacher.UserId,
            CreatedAtUtc = createdAt
        };
        Add(attachment);

        var material = new StudyMaterial
        {
            TenantId = t.TenantId,
            AcademicYearId = t.YearId,
            SectionId = sec.Id,
            SubjectId = t.SubjectIds[subject],
            TeacherId = teacher.Id,
            Title = title ?? $"{chapter}: chapter notes",
            Description = "Short notes with the key ideas, formulas and practice questions. Read them before the next class.",
            Type = StudyMaterialType.Pdf,
            AttachmentId = attachment.Id,
            AllowDownload = allowDownload,
            CreatedAtUtc = createdAt
        };
        Add(material);
        return material;
    }

    private StudyMaterial AddNoteMaterial(TenantCtx t, Sec sec, string subject, Tch teacher, string title, string text, DateTime createdAt)
    {
        var material = new StudyMaterial
        {
            TenantId = t.TenantId,
            AcademicYearId = t.YearId,
            SectionId = sec.Id,
            SubjectId = t.SubjectIds[subject],
            TeacherId = teacher.Id,
            Title = title,
            Description = text,
            Type = StudyMaterialType.Note,
            AllowDownload = true,
            CreatedAtUtc = createdAt
        };
        Add(material);
        return material;
    }

    /// <summary>
    /// QuestPDF's built-in font (Lato) has no angle, triangle or subscript-n signs, and it refuses to draw text with
    /// missing signs. Spell those out so new notes can't stop the generator.
    /// </summary>
    private static string PdfSafe(string text) => text
        .Replace("∠", "angle ", StringComparison.Ordinal)
        .Replace("△", "triangle ", StringComparison.Ordinal)
        .Replace("ₙ", "n", StringComparison.Ordinal);

    private static byte[] BuildNotesPdf(string institute, string title, string subtitle, string teacher, IReadOnlyList<DemoContent.NoteSection> sections)
    {
        institute = PdfSafe(institute);
        title = PdfSafe(title);
        subtitle = PdfSafe(subtitle);
        teacher = PdfSafe(teacher);
        sections = sections.Select(s => s with { Heading = PdfSafe(s.Heading), Points = s.Points.Select(PdfSafe).ToArray() }).ToList();
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(x => x.FontSize(11).FontColor(Colors.Grey.Darken4));

                page.Header().Column(col =>
                {
                    col.Item().Text(institute).FontSize(10).FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingTop(2).Text(title).FontSize(20).Bold().FontColor(Colors.Indigo.Darken2);
                    col.Item().Text(subtitle).FontSize(10).FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingTop(8).LineHorizontal(1.2f).LineColor(Colors.Indigo.Lighten2);
                });

                page.Content().PaddingVertical(14).Column(col =>
                {
                    col.Spacing(12);
                    foreach (var section in sections)
                    {
                        col.Item().Column(block =>
                        {
                            block.Spacing(4);
                            block.Item().Text(section.Heading).FontSize(13).SemiBold().FontColor(Colors.Indigo.Darken1);
                            foreach (var point in section.Points)
                            {
                                block.Item().PaddingLeft(8).Row(row =>
                                {
                                    row.ConstantItem(14).Text("•").FontColor(Colors.Indigo.Medium);
                                    row.RelativeItem().Text(point);
                                });
                            }
                        });
                    }

                    col.Item().PaddingTop(10).Background(Colors.Grey.Lighten4).Padding(10)
                        .Text("Tip: revise these notes for ten minutes every day this week, and bring your doubts to class.")
                        .FontSize(10).Italic().FontColor(Colors.Grey.Darken2);
                });

                page.Footer().AlignCenter().Text(text =>
                {
                    text.DefaultTextStyle(x => x.FontSize(9).FontColor(Colors.Grey.Darken1));
                    text.Span($"{teacher} · Page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        }).GeneratePdf();
    }

    // ───────────────────────── Marks ─────────────────────────

    private void SetMark(TenantCtx t, Guid examTypeId, Stu st, string subject, decimal obtained, decimal max, Guid enteredBy, DateTime createdAt,
        string? remarks = null, bool absent = false, Guid? attemptId = null)
    {
        var subjectId = t.SubjectIds[subject];
        var key = (examTypeId, st.Id, subjectId);
        t.Marks[key] = new MarkEntry
        {
            TenantId = t.TenantId,
            AcademicYearId = t.YearId,
            ExamTypeId = examTypeId,
            StudentId = st.Id,
            SubjectId = subjectId,
            SourceExamAttemptId = attemptId,
            MarksObtained = absent ? 0 : obtained,
            MaxMarks = max,
            GradeCode = absent ? null : GradeFor(t, obtained, max),
            IsAbsent = absent,
            Remarks = remarks,
            EnteredByUserId = enteredBy,
            CreatedAtUtc = createdAt
        };
    }

    private decimal ScoreFor(Stu st, string subject, decimal max, double shift = 0, double sd = 7, bool halfMarks = false)
    {
        if (st.Showcase) sd = Math.Min(sd, 3.5);
        var pct = Math.Clamp(Gaussian(st.SkillIn(subject) + shift, sd), 12, 100) / 100.0;
        var raw = (decimal)pct * max;
        return halfMarks ? Math.Round(raw * 2, MidpointRounding.AwayFromZero) / 2 : Math.Round(raw, MidpointRounding.AwayFromZero);
    }

    // ───────────────────────── Online exams ─────────────────────────

    private sealed record BankItem(Question Question, List<QuestionOption> Options, DemoContent.Q Source);

    private List<BankItem> AddQuestionBank(TenantCtx t, IEnumerable<DemoContent.Q> questions, Func<DemoContent.Q, Tch> author, DateTime createdAt)
    {
        var items = new List<BankItem>();
        foreach (var q in questions)
        {
            var question = new Question
            {
                TenantId = t.TenantId,
                SubjectId = t.SubjectIds[q.Subject],
                CreatedByTeacherId = author(q).Id,
                Type = q.Type,
                Prompt = q.Prompt,
                DefaultMarks = q.Type is QuestionType.ShortAnswer or QuestionType.LongAnswer ? 2m : 1m,
                Difficulty = q.Difficulty,
                CreatedAtUtc = createdAt.AddMinutes(items.Count)
            };
            Add(question);
            var options = new List<QuestionOption>();
            for (var i = 0; i < q.Options.Length; i++)
            {
                var option = new QuestionOption { QuestionId = question.Id, Text = q.Options[i], IsCorrect = q.Correct.Contains(i), SortOrder = i + 1, CreatedAtUtc = question.CreatedAtUtc };
                Add(option);
                options.Add(option);
            }
            items.Add(new BankItem(question, options, q));
        }
        return items;
    }

    private sealed class ExamBuild
    {
        public Exam Exam = null!;
        public readonly List<(ExamQuestion Question, BankItem Item)> Questions = new();
    }

    private ExamBuild AddExam(TenantCtx t, Sec sec, string subject, Tch teacher, string examType, string title, string instructions,
        DateTime starts, DateTime ends, int minutes, IReadOnlyList<BankItem> items, decimal marksEach, decimal negative,
        ExamStatus status, DateTime createdAt, Guid? approvedBy, DateTime? approvedAt)
    {
        var build = new ExamBuild();
        decimal Marks(BankItem i) => i.Source.Type is QuestionType.ShortAnswer or QuestionType.LongAnswer ? 2m : marksEach;
        var total = items.Sum(Marks);
        build.Exam = new Exam
        {
            TenantId = t.TenantId,
            AcademicYearId = t.YearId,
            ExamTypeId = t.ExamTypeIds[examType],
            SectionId = sec.Id,
            SubjectId = t.SubjectIds[subject],
            CreatedByTeacherId = teacher.Id,
            Title = title,
            Instructions = instructions,
            StartsAtUtc = starts,
            EndsAtUtc = ends,
            DurationMinutes = minutes,
            TotalMarks = total,
            PassingMarks = Math.Round(total * 0.35m, MidpointRounding.AwayFromZero),
            NegativeMarkingEnabled = negative > 0,
            Status = status,
            ApprovedByUserId = approvedBy,
            ApprovedAtUtc = approvedAt,
            CreatedAtUtc = createdAt
        };
        Add(build.Exam);

        var order = 1;
        foreach (var item in items)
        {
            var snapshots = item.Options.OrderBy(o => o.SortOrder).Select(o => new OptionSnapshot(o.Id.ToString(), o.Text, o.IsCorrect)).ToList();
            var eq = new ExamQuestion
            {
                ExamId = build.Exam.Id,
                SourceQuestionId = item.Question.Id,
                SortOrder = order++,
                Marks = Marks(item),
                NegativeMarks = ExamGrader.IsObjective(item.Source.Type) ? negative : 0m,
                TypeSnapshot = item.Source.Type,
                PromptSnapshot = item.Source.Prompt,
                OptionsSnapshotJson = JsonSerializer.Serialize(snapshots),
                CreatedAtUtc = createdAt
            };
            Add(eq);
            build.Questions.Add((eq, item));
        }

        Audit(t, teacher.UserId, "EXAM_CREATED", nameof(Exam), build.Exam.Id, new { title, Status = status.ToString(), TotalMarks = total }, createdAt);
        if (approvedBy is Guid approver && approvedAt is DateTime when && approver != teacher.UserId)
            Audit(t, approver, "EXAM_APPROVED", nameof(Exam), build.Exam.Id, new { title }, when);
        return build;
    }

    private static readonly string[] ShortAnswers =
    [
        "The angle of incidence is equal to the angle of reflection. The incident ray, the reflected ray and the normal all lie in the same plane.",
        "Light bends when it passes from water into air because its speed changes, so the pencil looks bent at the surface.",
        "Angle of incidence = angle of reflection, and both rays are on the same plane as the normal.",
        "Because of refraction. Light travels faster in air than in water.",
    ];

    /// <summary>One submitted attempt. Objective questions are scored with the app's own grader.</summary>
    private ExamAttempt AddAttempt(TenantCtx t, ExamBuild build, Stu st, DateTime startedAt, bool gradeWritten, Guid checkerUserId)
    {
        var exam = build.Exam;
        var deadline = Min(startedAt.AddMinutes(exam.DurationMinutes), exam.EndsAtUtc);
        var submittedAt = NotAfterNow(Min(startedAt.AddMinutes(Between(Math.Max(3, exam.DurationMinutes / 2), Math.Max(4, exam.DurationMinutes - 1))).AddSeconds(rng.Next(60)), deadline), 1);
        var attempt = new ExamAttempt
        {
            ExamId = exam.Id,
            StudentId = st.Id,
            AttemptNumber = 1,
            StartedAtUtc = startedAt,
            ServerDeadlineAtUtc = deadline,
            SubmittedAtUtc = submittedAt,
            ShuffleSeed = $"{exam.Id:N}:{st.Id:N}:1",
            CreatedAtUtc = startedAt
        };

        var subject = t.SubjectIds.First(s => s.Value == exam.SubjectId).Key;
        decimal auto = 0, manual = 0;
        var hasWritten = false;
        var step = 0;
        foreach (var (eq, item) in build.Questions)
        {
            step++;
            var savedAt = Min(startedAt.AddSeconds(40 * step + rng.Next(30)), submittedAt);
            if (ExamGrader.IsObjective(item.Source.Type))
            {
                var difficulty = item.Source.Difficulty switch { "Easy" => 0.12, "Hard" => -0.15, _ => 0.0 };
                var pCorrect = Math.Clamp(0.25 + st.SkillIn(subject) / 100.0 * 0.68 + difficulty, 0.12, 0.97);
                if (st.Showcase) pCorrect = Math.Max(pCorrect, 0.9);
                if (exam.NegativeMarkingEnabled && pCorrect < 0.55 && Chance(0.35)) continue; // left it blank rather than guess

                List<string> chosen;
                var correct = item.Options.Where(o => o.IsCorrect).Select(o => o.Id.ToString()).ToList();
                var wrong = item.Options.Where(o => !o.IsCorrect).Select(o => o.Id.ToString()).ToList();
                if (Chance(pCorrect) || wrong.Count == 0) chosen = correct;
                else if (item.Source.Type == QuestionType.MultipleChoice && correct.Count > 1 && Chance(0.5)) chosen = [correct[0]];
                else chosen = [Pick(wrong)];

                var snapshots = item.Options.Select(o => new OptionSnapshot(o.Id.ToString(), o.Text, o.IsCorrect)).ToList();
                var scored = ExamGrader.ScoreAnswer(eq.TypeSnapshot, eq.Marks, eq.NegativeMarks, exam.NegativeMarkingEnabled, snapshots, chosen) ?? 0m;
                auto += scored;
                Add(new AttemptAnswer { AttemptId = attempt.Id, ExamQuestionId = eq.Id, SelectedOptionIdsJson = JsonSerializer.Serialize(chosen), AwardedMarks = scored, SavedAtUtc = savedAt, CreatedAtUtc = savedAt });
            }
            else
            {
                hasWritten = true;
                var answer = new AttemptAnswer { AttemptId = attempt.Id, ExamQuestionId = eq.Id, SelectedOptionIdsJson = "[]", TextAnswer = Pick(ShortAnswers), SavedAtUtc = savedAt, CreatedAtUtc = savedAt };
                if (gradeWritten)
                {
                    var marks = Math.Clamp(Math.Round((decimal)Gaussian(st.SkillIn(subject) / 100.0 * (double)eq.Marks, 0.4) * 2, MidpointRounding.AwayFromZero) / 2, 0, eq.Marks);
                    answer.AwardedMarks = marks;
                    answer.TeacherComment = marks >= eq.Marks ? "Complete answer." : "Add the missing point.";
                    manual += marks;
                }
                Add(answer);
            }
        }

        auto = Math.Max(0m, auto);
        attempt.AutoScore = auto;
        if (!hasWritten)
        {
            attempt.ManualScore = 0m;
            attempt.FinalScore = auto;
            attempt.Status = ExamAttemptStatus.Graded;
        }
        else if (gradeWritten)
        {
            attempt.ManualScore = manual;
            attempt.FinalScore = auto + manual;
            attempt.Status = ExamAttemptStatus.Graded;
        }
        else
        {
            attempt.Status = ExamAttemptStatus.Submitted;
        }
        Add(attempt);

        Notify(t, st.UserId, $"Exam Submitted: {exam.Title}",
            hasWritten && !gradeWritten ? "Submitted! Final score will appear after teacher evaluation." : $"Instant score: {attempt.FinalScore}/{exam.TotalMarks}.", submittedAt);

        if (attempt.FinalScore is decimal final)
            SetMark(t, exam.ExamTypeId, st, subject, final, exam.TotalMarks, checkerUserId, submittedAt, $"Online Exam: {exam.Title}", attemptId: attempt.Id);
        return attempt;
    }

    // ───────────────────────── Fees ─────────────────────────

    private sealed record InstalmentPlan(string Label, string FeeHead, long AmountMinor, DateOnly Due, DateOnly Issue, int Sort);

    private static InvoiceStatus ResolveStatus(long total, long paid, DateOnly due, DateOnly asOf)
    {
        if (total <= 0 || paid >= total) return InvoiceStatus.Paid;
        if (paid > 0) return asOf > due ? InvoiceStatus.Overdue : InvoiceStatus.Partial;
        return asOf > due ? InvoiceStatus.Overdue : InvoiceStatus.Unpaid;
    }

    private static long DiscountAmount(long amount, Discount d) =>
        d.ValueType == DiscountValueType.Percent ? Money.ApplyPercentDiscount(amount, d.PercentValue) : Math.Min(d.FixedAmountMinor, amount);

    private static readonly string[] Banks = ["HDFC Bank", "State Bank of India", "ICICI Bank", "Bank of Maharashtra", "Axis Bank", "Kotak Mahindra Bank"];

    /// <summary>When (and how much) a family paid an instalment, from its paying habit.</summary>
    private List<(DateOnly Day, long Amount)> PaymentsFor(Stu st, InstalmentPlan inst, long total)
    {
        var result = new List<(DateOnly, long)>();
        if (total <= 0) return result;
        DateOnly Clamp(DateOnly d) => d < inst.Issue ? inst.Issue.AddDays(Between(0, 3)) : d;

        switch (st.PayStyle)
        {
            case 0: // pays on time
                result.Add((Clamp(st.EarlyPayer ? inst.Issue.AddDays(Between(0, 6)) : inst.Due.AddDays(-Between(0, 12))), total));
                break;
            case 1: // pays late
                result.Add((Clamp(inst.Due.AddDays(Between(3, 40))), total));
                break;
            case 2: // pays in two parts
                {
                    var first = total / 2 / 100 * 100;
                    result.Add((Clamp(inst.Due.AddDays(Between(-24, 8))), first));
                    result.Add((Clamp(inst.Due.AddDays(Between(25, 60))), total - first));
                    break;
                }
            default: // falling behind
                if (inst.Sort <= 1) result.Add((Clamp(inst.Due.AddDays(Between(15, 45))), total));
                else if (inst.Sort == 2) result.Add((Clamp(inst.Due.AddDays(Between(10, 35))), total * 2 / 5 / 100 * 100));
                break;
        }

        return result.Where(p => p.Item1 <= today).ToList();
    }

    private Payment AddPayment(TenantCtx t, Stu st, long amount, DateOnly day, PaymentMode mode, Guid? invoiceId, long advance = 0)
    {
        var counter = mode is PaymentMode.Cash or PaymentMode.Cheque;
        var paidAt = counter ? AtRandom(day, 9, 15) : AtRandom(day, 8, 22);
        if (paidAt > nowUtc) paidAt = nowUtc.AddMinutes(-rng.Next(10, 180));
        var payer = st.Parents.Count > 0 ? st.Parents[0].UserId : st.UserId;

        var payment = new Payment
        {
            TenantId = t.TenantId,
            StudentId = st.Id,
            Mode = mode,
            AmountMinor = amount,
            UnallocatedAdvanceMinor = advance,
            CurrencyCode = "INR",
            Status = PaymentStatus.Succeeded,
            PaidAtUtc = paidAt,
            CreatedAtUtc = paidAt,
            RecordedByUserId = mode == PaymentMode.Razorpay ? payer : t.AccountantUserId
        };

        switch (mode)
        {
            case PaymentMode.Razorpay:
                payment.GatewayOrderId = $"order_{RandomToken(14)}";
                payment.GatewayPaymentId = $"pay_{RandomToken(14)}";
                payment.ReferenceNumber = payment.GatewayPaymentId;
                payment.IdempotencyKey = $"rzp-{payment.GatewayOrderId}";
                break;
            case PaymentMode.Upi:
                payment.ReferenceNumber = $"UPI {RandomDigits(12)}";
                payment.IdempotencyKey = $"off-{payment.Id:N}";
                payment.Notes = "UPI payment checked at the fees counter.";
                break;
            case PaymentMode.Cash:
                payment.IdempotencyKey = $"off-{payment.Id:N}";
                payment.Notes = "Cash paid at the fees counter.";
                break;
            case PaymentMode.Cheque:
                payment.ReferenceNumber = $"Cheque {RandomDigits(6)}, {Pick(Banks)}";
                payment.IdempotencyKey = $"off-{payment.Id:N}";
                payment.Notes = "Cheque cleared.";
                break;
            default:
                payment.ReferenceNumber = $"NEFT UTR {RandomToken(4).ToUpperInvariant()}{RandomDigits(12)}";
                payment.IdempotencyKey = $"off-{payment.Id:N}";
                payment.Notes = "Bank transfer received.";
                break;
        }
        Add(payment);

        if (invoiceId is Guid invId)
            Add(new PaymentAllocation { PaymentId = payment.Id, InvoiceId = invId, AllocatedMinor = amount - advance, AllocatedAtUtc = paidAt, CreatedAtUtc = paidAt });

        var receiptNo = $"{t.ReceiptPrefix}{t.NextReceipt++}";
        Add(new Receipt { TenantId = t.TenantId, PaymentId = payment.Id, ReceiptNumber = receiptNo, IssuedAtUtc = paidAt, CreatedAtUtc = paidAt });

        if (paidAt > nowUtc.AddDays(-45))
            Notify(t, st.UserId, "Fee Payment Received", $"Received {Money.Format(amount)} via {mode}. Receipt: {receiptNo}.", paidAt.AddMinutes(1));
        if (mode != PaymentMode.Razorpay && paidAt > nowUtc.AddDays(-14) && Chance(0.25))
            Audit(t, t.AccountantUserId, "OFFLINE_PAYMENT_RECORDED", nameof(Payment), payment.Id,
                new { st.Name, Mode = mode.ToString(), AmountMinor = amount, UnallocatedAdvanceMinor = advance, receiptNo }, paidAt);
        return payment;
    }

    /// <summary>Fee structures, invoices for every issued instalment, and the payments families made.</summary>
    private async Task SeedFeesAsync(TenantCtx t, Func<Sec, IReadOnlyList<InstalmentPlan>> plansFor, CancellationToken ct)
    {
        foreach (var group in t.Sections.GroupBy(s => s.ClassRoomId))
        {
            var structure = new FeeStructure
            {
                TenantId = t.TenantId,
                AcademicYearId = t.YearId,
                ClassRoomId = group.Key,
                CurrencyCode = "INR",
                Frequency = t.IsSchool ? FeeFrequency.Quarterly : FeeFrequency.Custom,
                CreatedAtUtc = At(new DateOnly(2026, 3, 20), 11)
            };
            Add(structure);
            foreach (var inst in plansFor(group.First()))
                Add(new FeeInstalment { FeeStructureId = structure.Id, FeeHeadId = t.FeeHeadIds[inst.FeeHead], Label = inst.Label, AmountMinor = inst.AmountMinor, DueDate = inst.Due, SortOrder = inst.Sort, CreatedAtUtc = structure.CreatedAtUtc });
        }

        // Invoices are numbered in the order they were issued.
        var work = t.Students
            .SelectMany(st => plansFor(st.Section).Where(p => p.Issue <= today).Select(p => (Student: st, Plan: p)))
            .OrderBy(x => x.Plan.Issue).ThenBy(x => x.Plan.Sort).ThenBy(x => x.Student.Section.Grade).ThenBy(x => x.Student.Section.Label).ThenBy(x => x.Student.Name)
            .ToList();

        foreach (var (st, inst) in work)
        {
            var discounts = t.AppliedDiscounts.Where(d => d.StudentId == st.Id && (d.Discount.FeeHeadId == null || d.Discount.FeeHeadId == t.FeeHeadIds[inst.FeeHead])).Select(d => d.Discount).ToList();
            long discount = 0;
            foreach (var d in discounts) discount += DiscountAmount(inst.AmountMinor - discount, d);
            var total = Math.Max(0, inst.AmountMinor - discount);

            var invoice = new Invoice
            {
                TenantId = t.TenantId,
                InvoiceNumber = $"{t.InvoicePrefix}{t.NextInvoice++}",
                AcademicYearId = t.YearId,
                StudentId = st.Id,
                CurrencyCode = "INR",
                IssueDate = inst.Issue,
                DueDate = inst.Due,
                SubtotalMinor = inst.AmountMinor,
                DiscountMinor = discount,
                TotalMinor = total,
                CreatedAtUtc = At(inst.Issue, 10)
            };

            var paid = 0L;
            foreach (var (day, amount) in PaymentsFor(st, inst, total))
            {
                var mode = Chance(0.85) ? st.PayMode : Pick(new[] { PaymentMode.Upi, PaymentMode.Cash, PaymentMode.Razorpay });
                AddPayment(t, st, amount, day, mode, invoice.Id);
                t.PaidOn[(st.Id, inst.Label)] = day;
                paid += amount;
            }
            invoice.PaidMinor = paid;
            invoice.Status = ResolveStatus(total, paid, inst.Due, today);
            Add(invoice);
            Add(new InvoiceItem
            {
                InvoiceId = invoice.Id,
                FeeHeadId = t.FeeHeadIds[inst.FeeHead],
                DiscountId = discounts.FirstOrDefault()?.Id,
                Description = inst.Label,
                AmountMinor = inst.AmountMinor,
                DiscountMinor = discount,
                ItemType = InvoiceItemType.Fee,
                CreatedAtUtc = invoice.CreatedAtUtc
            });
            await FlushIfBigAsync(ct);
        }
    }

    private Discount AddDiscount(TenantCtx t, Stu st, DiscountKind kind, DiscountValueType type, decimal percent, long fixedMinor, string reason,
        ApprovalStatus status, DateTime requestedAt, string? feeHead = "TUITION")
    {
        var discount = new Discount
        {
            TenantId = t.TenantId,
            AcademicYearId = t.YearId,
            StudentId = st.Id,
            FeeHeadId = feeHead is null ? null : t.FeeHeadIds[feeHead],
            Kind = kind,
            ValueType = type,
            PercentValue = percent,
            FixedAmountMinor = fixedMinor,
            Reason = reason,
            ApprovalStatus = status,
            RequestedByUserId = t.AccountantUserId,
            CreatedAtUtc = requestedAt
        };
        if (status != ApprovalStatus.Pending)
        {
            discount.ApprovedByUserId = t.AdminUserId;
            discount.ApprovedAtUtc = NotAfterNow(requestedAt.AddHours(Between(4, 40)));
        }
        Add(discount);
        if (status == ApprovalStatus.Approved) t.AppliedDiscounts.Add((st.Id, discount));
        Audit(t, t.AccountantUserId, "DISCOUNT_CREATED", nameof(Discount), discount.Id, new { Student = st.Name, Kind = kind.ToString(), reason }, requestedAt);
        if (status != ApprovalStatus.Pending)
            Audit(t, t.AdminUserId, status == ApprovalStatus.Approved ? "DISCOUNT_APPROVED" : "DISCOUNT_REJECTED", nameof(Discount), discount.Id, new { Note = (string?)null }, discount.ApprovedAtUtc!.Value);
        return discount;
    }

    // ───────────────────────── Live video ─────────────────────────

    private LiveSession NewLive(TenantCtx t, LiveSessionKind kind, string title, string? agenda, DateTime startUtc, int minutes,
        Guid hostUserId, string hostName, Tch? teacher, Sec? sec, string? subject, Stu? student, DateTime createdAt)
    {
        var session = new LiveSession
        {
            TenantId = t.TenantId,
            Kind = kind,
            Status = LiveSessionStatus.Scheduled,
            Title = title,
            Agenda = agenda,
            ScheduledStartUtc = startUtc,
            DurationMinutes = minutes,
            HostUserId = hostUserId,
            HostName = hostName,
            TeacherId = teacher?.Id,
            StudentId = student?.Id,
            AcademicYearId = t.YearId,
            SectionId = sec?.Id,
            SubjectId = subject is null ? null : t.SubjectIds[subject],
            AutoAttendance = kind == LiveSessionKind.OnlineClass,
            CreatedByUserId = hostUserId,
            CreatedAtUtc = createdAt
        };
        session.RoomName = $"cd-{session.Id:N}";
        Audit(t, hostUserId, "LIVE_SESSION_SCHEDULED", nameof(LiveSession), session.Id,
            new { Kind = kind.ToString(), session.SectionId, session.StudentId, session.ScheduledStartUtc, session.DurationMinutes }, createdAt);
        return session;
    }

    private void AddParticipant(TenantCtx t, LiveSession s, Guid userId, string name, string role, Guid? studentId, DateTime firstJoin, DateTime left, bool rejoined)
    {
        var gap = rejoined ? rng.Next(60, 300) : 0;
        var lastJoin = rejoined ? firstJoin.AddSeconds((left - firstJoin).TotalSeconds * 0.5) : firstJoin;
        Add(new LiveSessionParticipant
        {
            TenantId = t.TenantId,
            LiveSessionId = s.Id,
            UserId = userId,
            DisplayName = name,
            RoleCode = role,
            StudentId = studentId,
            JoinRequestedAtUtc = (rejoined ? lastJoin : firstJoin).AddSeconds(-rng.Next(5, 25)),
            FirstJoinedAtUtc = firstJoin,
            LastJoinedAtUtc = lastJoin,
            LastLeftAtUtc = left,
            TotalSeconds = Math.Max(0, (int)(left - firstJoin).TotalSeconds - gap),
            JoinCount = rejoined ? 2 : 1,
            IsOnline = false,
            CreatedAtUtc = firstJoin
        });
    }

    /// <summary>An online class that took place: who joined, and the attendance sheet filled in from it.</summary>
    private void AddEndedOnlineClass(TenantCtx t, Sec sec, string subject, Tch teacher, string title, string? agenda, DateTime startUtc, int minutes, DateTime bookedAt)
    {
        var s = NewLive(t, LiveSessionKind.OnlineClass, title, agenda, startUtc, minutes, teacher.UserId, teacher.Name, teacher, sec, subject, null, bookedAt);
        var started = startUtc.AddMinutes(-Between(1, 4));
        var ended = startUtc.AddMinutes(minutes + Between(-4, 5));
        s.Status = LiveSessionStatus.Ended;
        s.StartedAtUtc = started;
        s.EndedAtUtc = ended;
        s.ClosedByHost = true;
        s.HasProviderEvents = true;
        AddParticipant(t, s, teacher.UserId, teacher.Name, "HOST", null, started, ended, false);

        var date = DateOnly.FromDateTime(started);
        var sheet = new AttendanceSession
        {
            TenantId = t.TenantId,
            AcademicYearId = t.YearId,
            SectionId = sec.Id,
            SubjectId = t.SubjectIds[subject],
            MarkedByTeacherId = teacher.Id,
            Mode = AttendanceMode.PeriodWise,
            AttendanceDate = date,
            LockedAtUtc = ended.AddHours(24),
            CreatedAtUtc = ended
        };
        Add(sheet);
        s.AttendanceSessionId = sheet.Id;

        var lateAfter = started.AddMinutes(LiveLateAfterMinutes);
        var joinedCount = 0;
        foreach (var st in sec.Students)
        {
            var leave = ApprovedLeaveOn(t, st, DateOnly.FromDateTime(startUtc + Ist));
            var joins = leave is null && Chance(Math.Clamp(st.AttendRate - 0.06, 0.4, 0.97));
            AttendanceStatus status;
            string? remarks = null;
            if (joins)
            {
                joinedCount++;
                var first = started.AddSeconds(Chance(0.85) ? rng.Next(20, 6 * 60) : rng.Next(11 * 60, 25 * 60));
                var left = Chance(0.12) ? ended.AddMinutes(-Between(5, 20)) : ended.AddSeconds(-rng.Next(0, 40));
                AddParticipant(t, s, st.UserId, st.Name, "STUDENT", st.Id, first, left, Chance(0.15));
                status = first > lateAfter ? AttendanceStatus.Late : AttendanceStatus.Present;
                remarks = "Joined the online class";
            }
            else
            {
                status = leave is null ? AttendanceStatus.Absent : AttendanceStatus.Leave;
            }
            Add(new AttendanceRecord { SessionId = sheet.Id, StudentId = st.Id, Status = status, Remarks = remarks, MarkedViaLeaveId = leave?.Id, CreatedAtUtc = ended });
        }

        Add(s);
        Audit(t, teacher.UserId, "LIVE_SESSION_ENDED", nameof(LiveSession), s.Id, new { s.Title, joined = joinedCount }, ended);
        Audit(t, teacher.UserId, "ATTENDANCE_FILLED_FROM_ONLINE_CLASS", nameof(LiveSession), s.Id,
            new { sheetId = sheet.Id, date, mode = "PeriodWise", joined = joinedCount, students = sec.Students.Count }, ended);
    }

    private const int LiveLateAfterMinutes = 10;

    private static string When(DateTime utc) => (utc + Ist).ToString("ddd d MMM, h:mm tt", CultureInfo.InvariantCulture);

    private void AddScheduledOnlineClass(TenantCtx t, Sec sec, string subject, Tch teacher, string title, string? agenda, DateTime startUtc, int minutes, DateTime bookedAt)
    {
        var s = NewLive(t, LiveSessionKind.OnlineClass, title, agenda, startUtc, minutes, teacher.UserId, teacher.Name, teacher, sec, subject, null, bookedAt);
        Add(s);
        foreach (var st in sec.Students)
            Notify(t, st.UserId, "Online class booked",
                $"{t.SubjectNames[subject]} online class with {teacher.Name} on {When(startUtc)}. Join it in ClassDesk at that time.",
                bookedAt.AddMinutes(1), $"live:{s.Id:N}:booked:{st.UserId:N}");
    }

    private void AddMeeting(TenantCtx t, Stu student, Guid hostUserId, string hostName, Tch? teacher, string title, string agenda,
        DateTime startUtc, int minutes, DateTime bookedAt, LiveSessionStatus status, string? cancelReason = null)
    {
        var s = NewLive(t, LiveSessionKind.ParentMeeting, title, agenda, startUtc, minutes, hostUserId, hostName, teacher, null, null, student, bookedAt);
        s.Status = status;
        foreach (var (parentId, _) in student.Parents)
            Notify(t, parentId, "Parent–teacher meeting booked",
                $"{hostName} booked a video meeting about {student.Name} on {When(startUtc)}. You can join it in ClassDesk at that time.",
                bookedAt.AddMinutes(1), $"live:{s.Id:N}:booked:{parentId:N}");

        if (status == LiveSessionStatus.Ended)
        {
            var started = startUtc.AddMinutes(-Between(0, 3));
            var ended = startUtc.AddMinutes(minutes + Between(-6, 4));
            s.StartedAtUtc = started;
            s.EndedAtUtc = ended;
            s.ClosedByHost = true;
            s.HasProviderEvents = true;
            AddParticipant(t, s, hostUserId, hostName, "HOST", null, started, ended, false);
            foreach (var (parentId, parentName) in student.Parents)
                AddParticipant(t, s, parentId, parentName, "PARENT", null, started.AddSeconds(rng.Next(30, 240)), ended.AddSeconds(-rng.Next(0, 30)), false);
            Audit(t, hostUserId, "LIVE_SESSION_ENDED", nameof(LiveSession), s.Id, new { s.Title }, ended);
        }
        else if (status == LiveSessionStatus.Cancelled)
        {
            s.CancelReason = cancelReason;
            var cancelledAt = NotAfterNow(bookedAt.AddHours(Between(6, 30)));
            foreach (var (parentId, _) in student.Parents)
                Notify(t, parentId, "Parent–teacher meeting cancelled",
                    $"The meeting about {student.Name} on {When(startUtc)} was cancelled. {cancelReason}", cancelledAt, $"live:{s.Id:N}:cancelled:{parentId:N}");
            Audit(t, hostUserId, "LIVE_SESSION_CANCELLED", nameof(LiveSession), s.Id, new { reason = cancelReason }, cancelledAt);
        }
        Add(s);
    }

    // ───────────────────────── Notices, calendar, notifications, audit ─────────────────────────

    private Notice AddNotice(TenantCtx t, Guid authorUserId, string title, string body, DateTime publishedAt, bool pinned,
        IEnumerable<(NoticeTargetType Type, string? Value)> targets, IReadOnlyCollection<Guid> recipients, IReadOnlyCollection<Guid> demoReaders)
    {
        var notice = new Notice
        {
            TenantId = t.TenantId,
            AuthorUserId = authorUserId,
            Title = title,
            Body = body,
            IsPinned = pinned,
            PublishedAtUtc = publishedAt,
            CreatedAtUtc = publishedAt
        };
        Add(notice);
        foreach (var (type, value) in targets)
            Add(new NoticeTarget { NoticeId = notice.Id, TargetType = type, TargetValue = value, CreatedAtUtc = publishedAt });

        var age = nowUtc - publishedAt;
        if (age < TimeSpan.FromDays(12))
            foreach (var uid in recipients)
                Notify(t, uid, title, body, publishedAt.AddMinutes(1), $"notice:{notice.Id}:{uid}");

        // Most people have opened the older notices; the newest are still unread for many.
        var readShare = age.TotalDays switch { < 1 => 0.15, < 3 => 0.45, < 7 => 0.65, _ => 0.85 };
        foreach (var uid in recipients)
        {
            var isDemo = demoReaders.Contains(uid);
            if (isDemo ? age.TotalDays < 4 : !Chance(readShare)) continue;
            var readAt = publishedAt.AddMinutes(rng.Next(10, (int)Math.Max(20, Math.Min(age.TotalMinutes - 5, 3 * 24 * 60))));
            Add(new NoticeRead { NoticeId = notice.Id, UserId = uid, ReadAtUtc = NotAfterNow(readAt) });
        }

        Audit(t, authorUserId, "NOTICE_POSTED", nameof(Notice), notice.Id, new { title, pinned }, publishedAt);
        return notice;
    }

    private void AddEvent(TenantCtx t, string title, string? description, CalendarEventType type, DateOnly from, DateOnly to, DateTime createdAt)
    {
        var ev = new CalendarEvent { TenantId = t.TenantId, AcademicYearId = t.YearId, Title = title, Description = description, Type = type, StartDate = from, EndDate = to, CreatedAtUtc = createdAt };
        Add(ev);
    }

    private void Notify(TenantCtx t, Guid userId, string title, string body, DateTime atUtc, string? dedupKey = null)
    {
        var at = NotAfterNow(atUtc, 1);
        Add(new NotificationLog
        {
            TenantId = t.TenantId,
            UserId = userId,
            Channel = NotificationChannel.Push,
            Title = title,
            Body = body,
            Status = NotificationStatus.Sent,
            DedupKey = dedupKey,
            SentAtUtc = at,
            CreatedAtUtc = at
        });
    }

    private void Audit(TenantCtx t, Guid? actor, string action, string entityType, Guid entityId, object? values, DateTime atUtc) =>
        Audit(t, actor, action, entityType, entityId.ToString(), values, atUtc);

    private void Audit(TenantCtx t, Guid? actor, string action, string entityType, string entityId, object? values, DateTime atUtc)
    {
        var at = NotAfterNow(atUtc, 1);
        Add(new AuditLog
        {
            TenantId = t.TenantId,
            ActorUserId = actor,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            NewValuesJson = values is null ? null : JsonSerializer.Serialize(values),
            IpAddress = $"192.168.1.{Between(20, 80)}",
            OccurredAtUtc = at,
            CreatedAtUtc = at
        });
    }

    /// <summary>The base seed's "system set up" entry is dated to the moment it ran; date it to before the term instead.</summary>
    private async Task BackdateBaseSeedAuditAsync(DateTime whenUtc, CancellationToken ct)
    {
        foreach (var entry in await db.AuditLogs.Where(a => a.Action == "SYSTEM_SEEDED").ToListAsync(ct))
        {
            entry.OccurredAtUtc = whenUtc;
            entry.CreatedAtUtc = whenUtc;
        }
    }

    /// <summary>The base seed's people were added the moment it ran; date them to when the institute started using ClassDesk.</summary>
    private async Task BackdateBasePeopleAsync(DateTime whenUtc, CancellationToken ct)
    {
        await db.Users.ExecuteUpdateAsync(s => s.SetProperty(x => x.CreatedAtUtc, whenUtc), ct);
        await db.Students.ExecuteUpdateAsync(s => s.SetProperty(x => x.CreatedAtUtc, whenUtc), ct);
        await db.Teachers.ExecuteUpdateAsync(s => s.SetProperty(x => x.CreatedAtUtc, whenUtc), ct);
        await db.Parents.ExecuteUpdateAsync(s => s.SetProperty(x => x.CreatedAtUtc, whenUtc), ct);
    }

    private async Task FinishTenantAsync(TenantCtx t, long admissionNext, CancellationToken ct)
    {
        foreach (var mark in t.Marks.Values) Add(mark);
        await FlushAsync(ct);

        // Saving stamps "last changed" with the current time; the substitutions list shows it, so use the real date.
        await db.TimetableSubstitutions.ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAtUtc, x => x.CreatedAtUtc), ct);

        var sequences = await db.NumberSequences.ToListAsync(ct);
        foreach (var seq in sequences)
        {
            seq.NextValue = seq.Key switch
            {
                "INVOICE" => t.NextInvoice,
                "RECEIPT" => t.NextReceipt,
                "ADMISSION" => admissionNext,
                _ => seq.NextValue
            };
        }

        // Shown in the activity log as "Demo data added", just after the institute's first setup entry.
        var markerAt = t.IsSchool ? At(new DateOnly(2026, 4, 1), 8) : At(new DateOnly(2026, 5, 2), 9, 5);
        Add(new AuditLog
        {
            TenantId = t.TenantId,
            ActorUserId = null,
            Action = MarkerAction,
            EntityType = "System",
            EntityId = t.YearId.ToString(),
            NewValuesJson = JsonSerializer.Serialize(new { students = t.Students.Count, teachers = t.Teachers.Count, sections = t.Sections.Count }),
            OccurredAtUtc = markerAt,
            CreatedAtUtc = markerAt
        });
        await FlushAsync(ct);
    }
}
