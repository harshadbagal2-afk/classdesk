using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.Finance;
using ClassDesk.Domain.Entities.Learning;
using ClassDesk.Domain.Entities.Live;
using ClassDesk.Domain.Entities.Operations;
using ClassDesk.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using ExamGrader = ClassDesk.Application.Features.Exams.ExamGrader;

namespace ClassDesk.Infrastructure.Persistence.Seeding;

/// <summary>ClassDesk Public School (Pune): Grades 6–10, two sections each, 300 students and 16 teachers.</summary>
public sealed partial class DemoDataSeeder
{
    /// <summary>One parent account and the children linked to it.</summary>
    private sealed class Family
    {
        public DemoContent.NamePool Pool = DemoContent.General;
        public string Surname = string.Empty;
        public string Address = string.Empty;
        public Guid ParentId;
        public Guid ParentUserId;
        public string ParentName = string.Empty;
        public string ParentPhone = string.Empty;
        public readonly List<Stu> Children = new();
    }

    private static readonly (string Name, string Code, string Qualification, int JoinedYear)[] SchoolTeacherSpecs =
    [
        ("Vikas Deshpande", "EMP-004", "M.Sc. Mathematics, B.Ed.", 2019),
        ("Swati Gokhale", "EMP-005", "B.Sc., B.Ed. (Mathematics and Science)", 2020),
        ("Amit Bhosale", "EMP-006", "M.Sc. Zoology, B.Ed.", 2018),
        ("Meenal Apte", "EMP-007", "M.A. English, B.Ed.", 2021),
        ("Farhan Shaikh", "EMP-008", "B.A. English and History, B.Ed.", 2022),
        ("Rekha Tiwari", "EMP-009", "M.A. Hindi, B.Ed.", 2017),
        ("Sanjay Mishra", "EMP-010", "M.A. Hindi, B.Ed.", 2020),
        ("Madhuri Jadhav", "EMP-011", "M.A. Marathi, B.Ed.", 2016),
        ("Prakash Shinde", "EMP-012", "M.A. Marathi, B.Ed.", 2021),
        ("Anjali Nair", "EMP-013", "M.A. History, B.Ed.", 2019),
        ("Deepa Iyer", "EMP-014", "M.A. Geography, B.Ed.", 2022),
        ("Nikhil Jagtap", "EMP-015", "MCA", 2023),
        ("Sunil Pawar", "EMP-016", "B.P.Ed., M.P.Ed.", 2015),
    ];

    /// <summary>Who teaches what (20–24 periods a week each).</summary>
    private static readonly (string Teacher, string Subject, string[] Sections)[] SchoolLoads =
    [
        ("Priya Sharma", "MATH", ["9A", "9B", "10A", "10B"]),
        ("Rohan Patil", "SCI", ["9A", "9B", "10A", "10B"]),
        ("Sneha Joshi", "ENG", ["9A", "9B", "10A", "10B"]),
        ("Vikas Deshpande", "MATH", ["6A", "6B", "7A", "7B"]),
        ("Swati Gokhale", "MATH", ["8A", "8B"]),
        ("Swati Gokhale", "SCI", ["8A", "8B"]),
        ("Amit Bhosale", "SCI", ["6A", "6B", "7A", "7B"]),
        ("Meenal Apte", "ENG", ["6A", "6B", "7A", "7B"]),
        ("Farhan Shaikh", "ENG", ["8A", "8B"]),
        ("Farhan Shaikh", "HIST", ["8A", "8B"]),
        ("Farhan Shaikh", "GEO", ["8A", "8B"]),
        ("Rekha Tiwari", "HINDI", ["6A", "6B", "7A", "7B", "8A"]),
        ("Sanjay Mishra", "HINDI", ["8B", "9A", "9B", "10A", "10B"]),
        ("Madhuri Jadhav", "MAR", ["6A", "6B", "7A", "7B", "8A"]),
        ("Prakash Shinde", "MAR", ["8B", "9A", "9B", "10A", "10B"]),
        ("Anjali Nair", "HIST", ["9A", "9B", "10A", "10B"]),
        ("Anjali Nair", "GEO", ["9A", "9B", "10A", "10B"]),
        ("Deepa Iyer", "HIST", ["6A", "6B", "7A", "7B"]),
        ("Deepa Iyer", "GEO", ["6A", "6B", "7A", "7B"]),
        ("Nikhil Jagtap", "COMP", ["6A", "6B", "7A", "7B", "8A", "8B", "9A", "9B", "10A", "10B"]),
        ("Sunil Pawar", "PE", ["6A", "6B", "7A", "7B", "8A", "8B", "9A", "9B", "10A", "10B"]),
    ];

    private static readonly Dictionary<string, string> SchoolClassTeachers = new()
    {
        ["6A"] = "Vikas Deshpande", ["6B"] = "Amit Bhosale", ["7A"] = "Meenal Apte", ["7B"] = "Deepa Iyer",
        ["8A"] = "Swati Gokhale", ["8B"] = "Farhan Shaikh", ["9A"] = "Priya Sharma", ["9B"] = "Sneha Joshi",
        ["10A"] = "Rohan Patil", ["10B"] = "Anjali Nair",
    };

    private static readonly Dictionary<string, string> SchoolRooms = new()
    {
        ["6A"] = "101", ["6B"] = "102", ["7A"] = "103", ["7B"] = "104", ["8A"] = "201",
        ["8B"] = "202", ["9A"] = "203", ["9B"] = "204", ["10A"] = "301", ["10B"] = "302",
    };

    private static readonly (TimeOnly Start, TimeOnly End)[] SchoolPeriods =
    [
        (new(8, 30), new(9, 15)), (new(9, 20), new(10, 5)), (new(10, 20), new(11, 5)), (new(11, 10), new(11, 55)),
        (new(12, 30), new(13, 15)), (new(13, 20), new(14, 5)), (new(14, 10), new(14, 55)),
    ];

    private const string MathChecklist =
        "1. Read the solved examples in the textbook once more.\n2. Solve every exercise question without looking at the answers.\n" +
        "3. Write all the formulas from this chapter on one page and revise it daily.\n4. Mark the questions you got wrong and redo them on Saturday.\n" +
        "Bring your doubts to the next class.";

    private const string ScienceKeyTerms =
        "Learn the meaning of every word printed in bold in this chapter. Draw the main diagrams twice and label them neatly. " +
        "Revise the activities and their results — they are often asked in tests. Write one line on each key term in your notebook.";

    private const string ReadingList =
        "Read one short story every week and write three lines about it:\n• The Gift of the Magi — O. Henry\n• The Last Leaf — O. Henry\n" +
        "• The Necklace — Guy de Maupassant\n• Kabuliwala — Rabindranath Tagore\n• The Night Train at Deoli — Ruskin Bond";

    private static readonly (string Title, string Text)[] HindiNotes =
    [
        ("संधि — नियम और उदाहरण", "स्वर संधि, व्यंजन संधि और विसर्ग संधि के मुख्य नियम उदाहरण सहित। उदाहरण: विद्या + आलय = विद्यालय, सत् + आचार = सदाचार, निः + चल = निश्चल।"),
        ("मुहावरे — अर्थ और प्रयोग", "आँखों का तारा — बहुत प्यारा; नौ दो ग्यारह होना — भाग जाना; ईद का चाँद होना — बहुत दिनों बाद दिखाई देना; हाथ-पैर फूल जाना — घबरा जाना। हर मुहावरे का एक वाक्य बनाइए।"),
        ("पत्र लेखन का प्रारूप", "औपचारिक पत्र: प्रेषक का पता, दिनांक, प्राप्तकर्ता का पता, विषय, संबोधन, मुख्य भाग, समापन और हस्ताक्षर। अनौपचारिक पत्र में विषय नहीं लिखा जाता।"),
    ];

    private static readonly (string Title, string Text)[] MarathiNotes =
    [
        ("समास — प्रकार व उदाहरणे", "समासाचे मुख्य प्रकार: अव्ययीभाव, तत्पुरुष, द्वंद्व आणि बहुव्रीही. उदाहरणे: प्रतिदिन (अव्ययीभाव), राजवाडा (तत्पुरुष), आईवडील (द्वंद्व), नीलकंठ (बहुव्रीही)."),
        ("वाक्प्रचार — अर्थ", "कान टवकारणे — लक्षपूर्वक ऐकणे; डोळे भरून येणे — गहिवरणे; हात देणे — मदत करणे; पाठ थोपटणे — कौतुक करणे. प्रत्येक वाक्प्रचाराचा वाक्यात उपयोग करा."),
        ("अलंकार — ओळख", "उपमा, उत्प्रेक्षा, रूपक आणि अनुप्रास या अलंकारांची व्याख्या व प्रत्येकी दोन उदाहरणे वहीत लिहा."),
    ];

    private static long SchoolTuition(int grade) => Money.FromMajor(grade switch { 6 => 9000, 7 => 9500, 8 => 10000, 9 => 12000, _ => 15000 });

    /// <summary>A time that is still at least 45 minutes ahead: the given day, or the next day if that time has passed.</summary>
    private DateTime StillAhead(DateOnly day, int hour, int minute = 0)
    {
        var at = At(day, hour, minute);
        while (at < nowUtc.AddMinutes(45)) at = at.AddDays(1);
        return at;
    }

    private async Task SeedSchoolAsync(Guid tenantId, CancellationToken ct)
    {
        var t = new TenantCtx
        {
            TenantId = tenantId,
            IsSchool = true,
            InstituteName = "ClassDesk Public School",
            AttendanceFrom = new DateOnly(2026, 6, 15),
            SyllabusEnd = new DateOnly(2027, 2, 10),
            InvoicePrefix = "INV-2026-",
            ReceiptPrefix = "RCP-2026-",
            NextInvoice = 1001,
            NextReceipt = 1001,
            PeriodTimes = SchoolPeriods
        };
        t.IsWorkingDay = d => d >= t.AttendanceFrom && d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !InRanges(SchoolHolidays, d);
        BuildWorkingDays(t);
        var setupAt = At(new DateOnly(2026, 4, 1), 10);

        // ── Base seed: year and office staff ──
        var year = await db.AcademicYears.FirstAsync(y => y.IsActive, ct);
        t.YearId = year.Id;
        var admin = await db.Users.FirstAsync(u => u.Email == "admin@classdesk.school", ct);
        var accountant = await db.Users.FirstAsync(u => u.Email == "accountant@classdesk.school", ct);
        t.AdminUserId = admin.Id;
        t.AdminName = admin.FullName;
        t.AccountantUserId = accountant.Id;

        await ClearBaseActivityAsync(t, ct);
        await LoadBandsAsync(t, ct);
        await BackdateBaseSeedAuditAsync(At(new DateOnly(2026, 3, 20), 9), ct);
        await BackdateBasePeopleAsync(At(new DateOnly(2026, 3, 20), 9, 30), ct);

        // ── Subjects, classes, exam types, fee heads ──
        var subjects = await db.Subjects.ToListAsync(ct);
        foreach (var (code, name) in new[] { ("MAR", "Marathi"), ("GEO", "Geography"), ("PE", "Physical Education") })
        {
            var s = new Subject { TenantId = tenantId, Code = code, Name = name, CreatedAtUtc = setupAt };
            Add(s);
            subjects.Add(s);
        }
        foreach (var s in subjects)
        {
            t.SubjectIds[s.Code] = s.Id;
            t.SubjectNames[s.Code] = s.Name;
        }
        var schoolSubjects = new[] { "MATH", "SCI", "ENG", "HINDI", "MAR", "HIST", "GEO", "COMP", "PE" };

        var classByGrade = (await db.ClassRooms.ToListAsync(ct)).ToDictionary(c => c.SortOrder);
        foreach (var g in new[] { 6, 7, 8 })
        {
            var c = new ClassRoom { TenantId = tenantId, Name = $"Grade {g}", SortOrder = g, CreatedAtUtc = setupAt };
            Add(c);
            classByGrade[g] = c;
        }

        // Online class tests get their own exam type, so they never overwrite the unit test marks.
        var examTypes = await db.ExamTypes.Where(e => e.AcademicYearId == year.Id).ToListAsync(ct);
        examTypes.First(e => e.Name == "Unit Test").WeightagePercent = 15m;
        var classTest = new ExamType { TenantId = tenantId, AcademicYearId = year.Id, Name = "Class Test", WeightagePercent = 5m, SortOrder = 5, CreatedAtUtc = setupAt };
        Add(classTest);
        examTypes.Add(classTest);
        foreach (var e in examTypes) t.ExamTypeIds[e.Name] = e.Id;

        foreach (var head in await db.FeeHeads.ToListAsync(ct)) t.FeeHeadIds[head.Code] = head.Id;

        // ── Teachers ──
        foreach (var bt in await db.Teachers.OrderBy(x => x.EmployeeCode).ToListAsync(ct))
            t.Teachers.Add(new Tch { Id = bt.Id, UserId = bt.UserId, Name = bt.FullName });
        var number = 4;
        foreach (var spec in SchoolTeacherSpecs)
        {
            var user = NewUser(tenantId, spec.Name, $"teacher{number}@classdesk.school", $"+9198000001{number:D2}", RoleCodes.Teacher, setupAt);
            number++;
            var teacher = new Teacher
            {
                TenantId = tenantId,
                UserId = user.Id,
                EmployeeCode = spec.Code,
                FullName = spec.Name,
                Qualification = spec.Qualification,
                JoinedOn = new DateOnly(spec.JoinedYear, 6, Between(8, 15)),
                IsActive = true,
                CreatedAtUtc = setupAt
            };
            Add(teacher);
            t.Teachers.Add(new Tch { Id = teacher.Id, UserId = user.Id, Name = spec.Name });
        }
        var teacherByName = t.Teachers.ToDictionary(x => x.Name);

        // ── Sections 6A–10B ──
        var baseSections = await db.Sections.ToListAsync(ct);
        foreach (var g in new[] { 6, 7, 8, 9, 10 })
        {
            foreach (var name in new[] { "A", "B" })
            {
                var label = $"{g}{name}";
                var classTeacher = teacherByName[SchoolClassTeachers[label]];
                var entity = baseSections.FirstOrDefault(s => s.ClassRoomId == classByGrade[g].Id && s.Name == name);
                if (entity is null)
                {
                    entity = new Section { TenantId = tenantId, ClassRoomId = classByGrade[g].Id, Name = name, Capacity = 35, ClassTeacherId = classTeacher.Id, CreatedAtUtc = setupAt };
                    Add(entity);
                }
                else
                {
                    entity.ClassTeacherId = classTeacher.Id;
                }

                var sec = new Sec { Id = entity.Id, ClassRoomId = classByGrade[g].Id, Grade = g, ClassName = $"Grade {g}", Name = name, Label = label, Room = SchoolRooms[label], ClassTeacher = classTeacher };
                sec.Subjects.AddRange(schoolSubjects);
                t.Sections.Add(sec);
            }
        }
        var secByLabel = t.Sections.ToDictionary(s => s.Label);

        var csId = (await db.ClassSubjects.Where(cs => cs.AcademicYearId == year.Id).ToListAsync(ct))
            .ToDictionary(cs => (cs.ClassRoomId, cs.SubjectId), cs => cs.Id);
        foreach (var g in classByGrade.Keys.OrderBy(x => x))
        {
            foreach (var code in schoolSubjects)
            {
                var key = (classByGrade[g].Id, t.SubjectIds[code]);
                if (csId.ContainsKey(key)) continue;
                var cs = new ClassSubject
                {
                    AcademicYearId = year.Id,
                    ClassRoomId = key.Item1,
                    SubjectId = key.Item2,
                    DefaultMaxMarks = code == "PE" ? 50m : 100m,
                    DefaultPassMarks = code == "PE" ? 18m : 35m,
                    CreatedAtUtc = setupAt
                };
                Add(cs);
                csId[key] = cs.Id;
            }
        }

        foreach (var (teacherName, subject, labels) in SchoolLoads)
        {
            var teacher = teacherByName[teacherName];
            foreach (var label in labels)
            {
                var sec = secByLabel[label];
                Add(new TeacherSubjectAssignment { AcademicYearId = year.Id, TeacherId = teacher.Id, SectionId = sec.Id, ClassSubjectId = csId[(sec.ClassRoomId, t.SubjectIds[subject])], CreatedAtUtc = setupAt });
                t.TeacherOf[(sec.Id, subject)] = teacher;
            }
        }
        await FlushAsync(ct);

        // ── Students and parents ──
        var admissionNext = await SeedSchoolStudentsAsync(t, setupAt, ct);
        var aarav = t.Students.First(s => s.Name == "Aarav Desai");
        var ananya = t.Students.First(s => s.Name == "Ananya Kulkarni");
        var kavya = t.Students.First(s => s.Name == "Kavya Desai");

        // ── Timetable: Monday to Friday, 7 periods, every period filled ──
        var weekly = new (string Subject, int Count)[] { ("MATH", 6), ("SCI", 6), ("ENG", 5), ("HINDI", 4), ("MAR", 4), ("HIST", 3), ("GEO", 3), ("COMP", 2), ("PE", 2) };
        var lessons = t.Sections
            .SelectMany(sec => weekly.SelectMany(w => Enumerable.Repeat(new Lesson(sec, w.Subject, t.TeacherOf[(sec.Id, w.Subject)]), w.Count)))
            .ToList();
        var grid = BuildTimetable(lessons, 5, SchoolPeriods.Length, s => s is "MATH" or "SCI" ? 2 : 1);
        // The app shows rooms as "Room 303", so rooms are numbers: 303 is the computer lab, and PE on the ground has no room.
        AddTimetableSlots(t, grid, (_, p) => SchoolPeriods[p], l => l.Subject switch { "COMP" => "303", "PE" => null, _ => l.Section.Room });
        await FlushAsync(ct);

        // ── Leave requests (before attendance, so approved leave shows as "Leave") ──
        SeedSchoolLeaves(t, aarav, secByLabel);

        // ── Attendance since June; 9A is left for Priya Sharma to mark today ──
        await SeedDailyAttendanceAsync(t, (sec, day) => day == today && sec.Label == "9A", _ => new TimeOnly(8, 35), ct);
        await FlushAsync(ct);

        // ── Marks: unit test (July) and mid-term (October) ──
        var markSubjects = new[] { "MATH", "SCI", "ENG", "HINDI", "MAR", "HIST", "GEO", "COMP" };
        foreach (var sec in t.Sections)
        {
            foreach (var subject in markSubjects)
            {
                var teacher = t.TeacherOf[(sec.Id, subject)];
                var unitAt = AtRandom(new DateOnly(2026, 7, 28).AddDays(rng.Next(0, 7)), 15, 19);
                var midAt = AtRandom(new DateOnly(2026, 10, 16).AddDays(rng.Next(0, 7)), 15, 19);
                var midMax = subject == "COMP" ? 50m : 80m;
                foreach (var st in sec.Students)
                {
                    var unitAbsent = Chance(0.006);
                    SetMark(t, t.ExamTypeIds["Unit Test"], st, subject, ScoreFor(st, subject, 25m, 2, 8, halfMarks: true), 25m, teacher.UserId, unitAt,
                        unitAbsent ? "Absent (medical)" : null, unitAbsent);
                    var midAbsent = Chance(0.005);
                    var mid = ScoreFor(st, subject, midMax);
                    SetMark(t, t.ExamTypeIds["Mid-Term"], st, subject, mid, midMax, teacher.UserId, midAt,
                        midAbsent ? "Absent (medical)" : MarkRemark(mid, midMax), midAbsent);
                }
                if (sec.Label is "9A" or "10A" or "7B")
                    Audit(t, teacher.UserId, "MARKS_SAVED", nameof(MarkEntry), sec.Id,
                        new { ExamType = "Mid-Term", Subject = t.SubjectNames[subject], Section = $"Grade {sec.Grade} {sec.Name}", Count = sec.Students.Count }, midAt);
            }
        }

        // ── Online class tests ──
        await SeedSchoolExamsAsync(t, secByLabel, teacherByName, aarav, ct);

        // ── Homework (the last five weeks and the coming week) ──
        await SeedHomeworkAsync(t, _ => new HomeworkPlan[]
        {
            new("MATH", 4, 10m), new("SCI", 4, 10m), new("ENG", 3, 10m), new("HINDI", 2, 10m),
            new("MAR", 2, 10m), new("HIST", 2, null), new("GEO", 1, null), new("COMP", 1, 10m)
        }, ct);
        await FlushAsync(ct);

        // ── Study material ──
        await SeedSchoolMaterialsAsync(t, ct);
        await FlushAsync(ct);

        // ── Notices and the school calendar ──
        await SeedSchoolNoticesAsync(t, secByLabel, classByGrade, aarav, ananya, ct);
        SeedSchoolCalendar(t);
        await FlushAsync(ct);

        // ── Online classes and parent–teacher meetings ──
        SeedSchoolLive(t, secByLabel, teacherByName, aarav, ananya, kavya);
        await FlushAsync(ct);

        // ── Substitutions ──
        SeedSchoolSubstitutions(t, teacherByName, secByLabel);
        await FlushAsync(ct);

        // ── Fees ──
        SeedSchoolDiscounts(t, aarav, kavya);
        var issued = new[]
        {
            ("Q1 Tuition", new DateOnly(2026, 4, 1)), ("Q2 Tuition", new DateOnly(2026, 7, 1)), ("Lab Fee", new DateOnly(2026, 7, 1)),
            ("Exam Fee", new DateOnly(2026, 9, 1)), ("Q3 Tuition", new DateOnly(2026, 10, 1)), ("Q4 Tuition", new DateOnly(2026, 12, 21)),
        };
        IReadOnlyList<InstalmentPlan> SchoolPlans(Sec sec)
        {
            var tuition = SchoolTuition(sec.Grade);
            var plans = new List<InstalmentPlan>
            {
                new("Q1 Tuition", "TUITION", tuition, new DateOnly(2026, 4, 15), new DateOnly(2026, 4, 1), 1),
                new("Q2 Tuition", "TUITION", tuition, new DateOnly(2026, 7, 15), new DateOnly(2026, 7, 1), 2),
                new("Exam Fee", "EXAM", Money.FromMajor(1500), new DateOnly(2026, 9, 15), new DateOnly(2026, 9, 1), 4),
                new("Q3 Tuition", "TUITION", tuition, new DateOnly(2026, 10, 15), new DateOnly(2026, 10, 1), 5),
                new("Q4 Tuition", "TUITION", tuition, new DateOnly(2027, 1, 15), new DateOnly(2026, 12, 21), 6),
            };
            if (sec.Grade >= 8) plans.Add(new("Lab Fee", "LAB", Money.FromMajor(2000), new DateOnly(2026, 7, 31), new DateOnly(2026, 7, 1), 3));
            return plans;
        }
        await SeedFeesAsync(t, SchoolPlans, ct);
        await FlushAsync(ct);
        SeedSchoolRefund(t);

        foreach (var g in classByGrade.Keys.OrderBy(x => x))
        {
            var group = t.Students.Where(s => s.Section.Grade == g).ToList();
            foreach (var (label, day) in issued)
            {
                var plan = SchoolPlans(group[0].Section).FirstOrDefault(p => p.Label == label);
                if (plan is null) continue;
                Audit(t, t.AccountantUserId, "INVOICES_GENERATED", nameof(Invoice), classByGrade[g].Id,
                    new { generated = group.Count, skipped = 0, totalBilled = plan.AmountMinor * group.Count }, At(day, 10, Between(0, 30)));
            }
        }

        await FinishTenantAsync(t, admissionNext, ct);
    }

    private static string? MarkRemark(decimal obtained, decimal max)
    {
        var pct = max <= 0 ? 0 : obtained * 100m / max;
        return pct >= 92 ? "Excellent work" : pct < 38 ? "Needs extra practice" : null;
    }

    private Stu NewStu(Guid id, Guid userId, string name, Gender gender, Sec sec)
    {
        var st = new Stu { Id = id, UserId = userId, Name = name, Gender = gender, Section = sec };
        st.Ability = Math.Clamp(Gaussian(66, 13), 30, 97);
        var r = rng.NextDouble();
        st.AttendRate = r < 0.05 ? 0.62 + rng.NextDouble() * 0.11 : r < 0.2 ? 0.8 + rng.NextDouble() * 0.08 : 0.9 + rng.NextDouble() * 0.09;
        st.LateRate = 0.005 + rng.NextDouble() * 0.03;
        var p = rng.NextDouble();
        st.PayStyle = p < 0.62 ? 0 : p < 0.86 ? 1 : p < 0.93 ? 2 : 3;
        var m = rng.NextDouble();
        st.PayMode = m < 0.35 ? PaymentMode.Razorpay : m < 0.65 ? PaymentMode.Upi : m < 0.8 ? PaymentMode.Cash : m < 0.9 ? PaymentMode.Cheque : PaymentMode.BankTransfer;
        st.EarlyPayer = Chance(0.3);
        foreach (var subject in sec.Subjects) st.Affinity[subject] = Gaussian(0, 7);
        return st;
    }

    private Family NewFamily(TenantCtx t, DemoContent.NamePool pool, string surname, string address, string email, string phone, DateTime createdAt)
    {
        var father = Chance(0.62);
        var name = $"{Pick(father ? pool.Fathers : pool.Mothers)} {surname}";
        var occupation = Pick(DemoContent.Occupations);
        if (father && occupation == "Homemaker") occupation = "Business owner";
        var user = NewUser(t.TenantId, name, email, phone, RoleCodes.Parent, createdAt);
        var parent = new Parent { TenantId = t.TenantId, UserId = user.Id, FullName = name, Occupation = occupation, Relation = father ? "Father" : "Mother", CreatedAtUtc = createdAt };
        Add(parent);
        t.ParentUsers.Add((user.Id, name));
        return new Family { Pool = pool, Surname = surname, Address = address, ParentId = parent.Id, ParentUserId = user.Id, ParentName = name, ParentPhone = phone };
    }

    /// <summary>Keeps the 30 base students (and their parents), fills every section to 30, and gives everyone a parent account.</summary>
    private async Task<long> SeedSchoolStudentsAsync(TenantCtx t, DateTime setupAt, CancellationToken ct)
    {
        var baseStudents = await db.Students.OrderBy(s => s.AdmissionNumber).ToListAsync(ct);
        var enrollments = await db.StudentEnrollments.Where(e => e.AcademicYearId == t.YearId).ToListAsync(ct);
        var baseParents = await db.Parents.ToListAsync(ct);
        var parentIds = baseParents.Select(p => p.Id).ToList();
        var parentUserIds = baseParents.Select(p => p.UserId).ToList();
        var links = await db.ParentStudents.Where(l => parentIds.Contains(l.ParentId)).ToListAsync(ct);
        var phones = await db.Users.Where(u => parentUserIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Phone ?? string.Empty, ct);

        // Rajesh Desai's two children share his surname.
        var kavyaEntity = baseStudents.First(s => s.AdmissionNumber == "ADM-2026-1016");
        kavyaEntity.FullName = "Kavya Desai";
        (await db.Users.FirstAsync(u => u.Id == kavyaEntity.UserId, ct)).FullName = "Kavya Desai";

        string NewAddress()
        {
            var (area, pin) = Pick(DemoContent.PuneAreas);
            return $"Flat {Between(1, 9)}0{Between(1, 4)}, {Pick(DemoContent.Societies)}, {area}, Pune {pin}";
        }

        var families = baseParents.ToDictionary(p => p.Id, p => new Family
        {
            Surname = p.FullName.Split(' ')[^1],
            Address = NewAddress(),
            ParentId = p.Id,
            ParentUserId = p.UserId,
            ParentName = p.FullName,
            ParentPhone = phones.GetValueOrDefault(p.UserId, string.Empty)
        });
        foreach (var f in families.Values) t.ParentUsers.Add((f.ParentUserId, f.ParentName));

        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parentNo = 3;

        foreach (var s in baseStudents)
        {
            var enrollment = enrollments.First(e => e.StudentId == s.Id);
            var sec = t.Sections.First(x => x.Id == enrollment.SectionId);
            var st = NewStu(s.Id, s.UserId, s.FullName, s.Gender, sec);
            usedNames.Add(s.FullName);

            var link = links.FirstOrDefault(l => l.StudentId == s.Id);
            Family family;
            if (link is not null)
            {
                family = families[link.ParentId];
            }
            else
            {
                family = NewFamily(t, DemoContent.General, s.FullName.Split(' ')[^1], NewAddress(),
                    $"parent{parentNo}@classdesk.school", $"+91983000{parentNo:D4}", setupAt);
                parentNo++;
                Add(new ParentStudent { ParentId = family.ParentId, StudentId = s.Id, IsPrimaryContact = true });
            }

            // The base seed put everyone on one street; each family gets its own address and contact number.
            s.Address = family.Address;
            s.EmergencyContact = family.ParentPhone;
            family.Children.Add(st);
            st.Parents.Add((family.ParentUserId, family.ParentName));
            sec.Students.Add(st);
            t.Students.Add(st);
        }

        // Demo accounts with a story: good students from a family that pays online, and one with poor attendance.
        void Shape(string name, double ability, double attend, bool early)
        {
            var st = t.Students.First(x => x.Name == name);
            st.Ability = ability;
            st.AttendRate = attend;
            st.PayStyle = 0;
            st.PayMode = PaymentMode.Razorpay;
            st.EarlyPayer = early;
            st.MakeShowcase(rng);
        }
        Shape("Aarav Desai", 84, 0.97, false);
        Shape("Kavya Desai", 78, 0.95, false);
        Shape("Ananya Kulkarni", 91, 0.985, true);
        var lowAttendance = t.Students.First(x => x.Name == baseStudents[2].FullName);
        lowAttendance.AttendRate = 0.69;
        lowAttendance.Ability = 52;
        lowAttendance.PayStyle = 1;

        // New students: 15 more in 9A and 10A, 30 in every other section.
        var newFamilies = new List<Family>();
        var created = new List<(Student Entity, DateOnly Admitted, bool ThisYear)>();
        var studentNo = 31;
        foreach (var sec in t.Sections)
        {
            var existing = sec.Students.Count;
            var batch = new List<(Student Entity, Stu Info)>();
            for (var i = existing; i < 30; i++)
            {
                Family? family = null;
                if (Chance(0.07))
                {
                    var options = newFamilies.Where(f => f.Children.Count == 1 && f.Children[0].Section.Grade != sec.Grade).ToList();
                    if (options.Count > 0) family = Pick(options);
                }

                var pool = family?.Pool ?? PickPool();
                var gender = Chance(0.5) ? Gender.Male : Gender.Female;
                string full;
                var tries = 0;
                do
                {
                    var first = Pick(gender == Gender.Male ? pool.Boys : pool.Girls);
                    full = $"{first} {family?.Surname ?? Pick(pool.Surnames)}";
                } while (usedNames.Contains(full) && ++tries < 60);
                usedNames.Add(full);

                if (family is null)
                {
                    family = NewFamily(t, pool, full.Split(' ')[^1], NewAddress(), $"parent{parentNo}@classdesk.school", $"+91983000{parentNo:D4}", setupAt);
                    parentNo++;
                    newFamilies.Add(family);
                }

                var thisYear = Chance(0.12);
                DateOnly admitted;
                if (thisYear)
                {
                    admitted = RandomDate(new DateOnly(2026, 4, 2), new DateOnly(2026, 6, 12));
                }
                else
                {
                    var y = 2026 - Between(1, sec.Grade - 1);
                    admitted = RandomDate(new DateOnly(y, 4, 1), new DateOnly(y, 6, 20));
                }

                var createdAt = At(admitted < new DateOnly(2026, 4, 1) ? new DateOnly(2026, 4, 1) : admitted, 11, Between(0, 50));
                var user = NewUser(t.TenantId, full, $"student{studentNo}@classdesk.school", $"+91981000{studentNo:D4}", RoleCodes.Student, createdAt);
                studentNo++;
                var bornFrom = new DateOnly(2020 - sec.Grade, 6, 1);
                var entity = new Student
                {
                    TenantId = t.TenantId,
                    UserId = user.Id,
                    AdmissionNumber = string.Empty,
                    FullName = full,
                    Gender = gender,
                    DateOfBirth = RandomDate(bornFrom, bornFrom.AddYears(1).AddDays(-1)),
                    Address = family.Address,
                    EmergencyContact = family.ParentPhone,
                    AdmittedOn = admitted,
                    IsActive = true,
                    CreatedAtUtc = createdAt
                };
                Add(entity);
                Add(new ParentStudent { ParentId = family.ParentId, StudentId = entity.Id, IsPrimaryContact = true });

                var st = NewStu(entity.Id, user.Id, full, gender, sec);
                if (family.Children.Count > 0)
                {
                    st.PayStyle = family.Children[0].PayStyle;
                    st.PayMode = family.Children[0].PayMode;
                    st.EarlyPayer = family.Children[0].EarlyPayer;
                }
                st.Parents.Add((family.ParentUserId, family.ParentName));
                family.Children.Add(st);
                batch.Add((entity, st));
                created.Add((entity, admitted, thisYear));
            }

            var roll = existing + 1;
            foreach (var (entity, st) in batch.OrderBy(b => b.Info.Name, StringComparer.Ordinal))
            {
                Add(new StudentEnrollment
                {
                    StudentId = entity.Id,
                    AcademicYearId = t.YearId,
                    ClassRoomId = sec.ClassRoomId,
                    SectionId = sec.Id,
                    RollNumber = $"{roll++:D2}",
                    Status = EnrollmentStatus.Active,
                    CreatedAtUtc = setupAt
                });
                sec.Students.Add(st);
                t.Students.Add(st);
            }
        }

        // Admission numbers follow the admission date: earlier years first; this year's continue the ADM-2026 series.
        var serial = 101;
        foreach (var x in created.Where(x => !x.ThisYear).OrderBy(x => x.Admitted))
        {
            x.Entity.AdmissionNumber = $"ADM-{x.Admitted.Year}-{serial:D4}";
            serial += Between(1, 3);
        }
        long admissionNext = 1031;
        foreach (var x in created.Where(x => x.ThisYear).OrderBy(x => x.Admitted))
        {
            x.Entity.AdmissionNumber = $"ADM-2026-{admissionNext++}";
            Audit(t, t.AdminUserId, "STUDENT_CREATED", nameof(Student), x.Entity.Id, new { x.Entity.FullName, x.Entity.AdmissionNumber }, x.Entity.CreatedAtUtc);
        }

        await FlushAsync(ct);
        return admissionNext;
    }

    private void SeedSchoolLeaves(TenantCtx t, Stu aarav, Dictionary<string, Sec> secByLabel)
    {
        AddLeave(t, aarav, new DateOnly(2026, 9, 21), new DateOnly(2026, 9, 22), "Viral fever. The doctor advised two days' rest.",
            LeaveRequestStatus.Approved, At(new DateOnly(2026, 9, 21), 7, 20), "Get well soon, Aarav.", fromParent: true);

        var pastDays = t.WorkingDays.Where(d => d >= new DateOnly(2026, 7, 1) && d < today.AddDays(-2)).ToList();
        foreach (var st in Shuffled(t.Students.Where(s => s != aarav)).Take(28))
        {
            var from = Pick(pastDays);
            var length = Chance(0.6) ? 1 : Chance(0.7) ? 2 : 3;
            var to = from;
            for (var i = 1; i < length; i++) to = ShiftToWorkingDay(t, to.AddDays(1));
            if (to >= today) continue;

            var sick = Chance(0.6);
            var reason = sick ? Pick(SickReasons) : Pick(FamilyReasons);
            var requested = sick ? At(from, 7, Between(0, 50)) : AtRandom(from.AddDays(-Between(2, 6)), 18, 22);
            // Medical leave is always approved; only a wedding or family function is sometimes turned down.
            var roll = rng.NextDouble();
            if (!sick && IsOptionalTrip(reason) && roll < 0.45)
                AddLeave(t, st, from, to, reason, LeaveRequestStatus.Rejected, requested, "Not approved: there is an important class that day. Please meet me first.");
            else if (!sick && roll > 0.88)
                AddLeave(t, st, from, to, reason, LeaveRequestStatus.Cancelled, requested);
            else
                AddLeave(t, st, from, to, reason, LeaveRequestStatus.Approved, requested,
                    sick ? Pick(new[] { "Get well soon.", "Approved. Please complete the missed classwork." }) : "Approved.");
        }

        // Waiting for the class teacher.
        var nextMonday = NextDay(today, DayOfWeek.Monday);
        AddLeave(t, aarav, ShiftToWorkingDay(t, nextMonday), ShiftToWorkingDay(t, nextMonday.AddDays(1)), "Family wedding in Nashik",
            LeaveRequestStatus.Pending, nowUtc.AddHours(-20), fromParent: true);
        var day3 = ShiftToWorkingDay(t, today.AddDays(3));
        AddLeave(t, Pick(secByLabel["9A"].Students.Where(s => s != aarav).ToList()), day3, day3, "Dental appointment", LeaveRequestStatus.Pending, nowUtc.AddHours(-5));
        var tomorrow = ShiftToWorkingDay(t, today.AddDays(1));
        AddLeave(t, Pick(secByLabel["10B"].Students), tomorrow, ShiftToWorkingDay(t, tomorrow.AddDays(1)), "Cousin's wedding in Kolhapur",
            LeaveRequestStatus.Pending, nowUtc.AddHours(-3), fromParent: true);
        AddLeave(t, Pick(secByLabel["7A"].Students), ShiftToWorkingDay(t, today.AddDays(2)), ShiftToWorkingDay(t, today.AddDays(4)),
            "Going to our native place for a family function", LeaveRequestStatus.Pending, nowUtc.AddDays(-1));
        var day7 = ShiftToWorkingDay(t, today.AddDays(7));
        AddLeave(t, Pick(secByLabel["10A"].Students), day7, day7, "Selected for the district chess tournament", LeaveRequestStatus.Pending, nowUtc.AddHours(-30));
    }

    /// <summary>A believable start time for an attempt: inside the exam window, in waking hours, and finished by now.</summary>
    private (DateTime Start, bool Ok) AttemptStart(Exam exam)
    {
        var latest = Min(exam.EndsAtUtc.AddMinutes(-exam.DurationMinutes), nowUtc.AddMinutes(-exam.DurationMinutes - 5));
        if (latest <= exam.StartsAtUtc) return (exam.StartsAtUtc, false);
        var start = exam.StartsAtUtc.AddMinutes(rng.NextDouble() * (latest - exam.StartsAtUtc).TotalMinutes);
        var hour = (start + Ist).Hour;
        if (hour < 7) start = start.AddHours(9);
        else if (hour >= 22) start = start.AddHours(-7);
        if (start < exam.StartsAtUtc) start = exam.StartsAtUtc.AddMinutes(rng.Next(5, 60));
        if (start > latest) start = latest;
        return (start, true);
    }

    private static Func<string, bool> PromptHas(params string[] words) => p => words.Any(w => p.Contains(w, StringComparison.Ordinal));
    private static Func<string, bool> PromptLacks(params string[] words) => p => !words.Any(w => p.Contains(w, StringComparison.Ordinal));

    private static List<BankItem> Questions(List<BankItem> bank, string subject, int grade, Func<string, bool>? keep = null) =>
        bank.Where(b => b.Source.Subject == subject && b.Source.Grade == grade && ExamGrader.IsObjective(b.Source.Type) && (keep is null || keep(b.Source.Prompt))).ToList();

    private async Task SeedSchoolExamsAsync(TenantCtx t, Dictionary<string, Sec> secByLabel, Dictionary<string, Tch> teacherByName, Stu aarav, CancellationToken ct)
    {
        var priya = teacherByName["Priya Sharma"];
        var rohan = teacherByName["Rohan Patil"];
        var sneha = teacherByName["Sneha Joshi"];
        var swati = teacherByName["Swati Gokhale"];
        var vikas = teacherByName["Vikas Deshpande"];
        Tch Author(DemoContent.Q q) => q.Subject switch
        {
            "MATH" => q.Grade switch { 6 or 7 => vikas, 8 => swati, _ => priya },
            "SCI" => q.Grade == 8 ? swati : rohan,
            _ => sneha
        };
        var bank = AddQuestionBank(t, DemoContent.SchoolQuestions, Author, At(new DateOnly(2026, 7, 6), 16));
        var admin = t.AdminUserId;
        const string rules = "Answer all questions. The timer keeps running if you leave the app, so finish in one go.";

        void Attempts(ExamBuild build, Sec sec, double share, Stu? skip = null, bool gradeWritten = true)
        {
            foreach (var st in sec.Students)
            {
                if (st == skip || !Chance(share)) continue;
                var (start, ok) = AttemptStart(build.Exam);
                if (ok) AddAttempt(t, build, st, start, gradeWritten, build.Exam.ApprovedByUserId ?? admin);
            }
        }

        // Finished class tests.
        var chapterTest = Questions(bank, "MATH", 9, PromptLacks("triangle", "cyclic", "perpendicular", "mean"));
        foreach (var label in new[] { "9A", "9B" })
        {
            var exam = AddExam(t, secByLabel[label], "MATH", priya, "Class Test", "Maths class test: chapters 1 to 4", rules,
                At(new(2026, 10, 27), 10), At(new(2026, 10, 29), 20), 30, chapterTest, 2m, 0m,
                label == "9A" ? ExamStatus.Closed : ExamStatus.Published, At(new(2026, 10, 22), 17), admin, At(new(2026, 10, 23), 9, 40));
            Attempts(exam, secByLabel[label], 0.92);
        }

        var chemistry = Questions(bank, "SCI", 10, PromptHas("chemical change", "zinc", "pH", "balanced", "metals"));
        foreach (var label in new[] { "10A", "10B" })
        {
            var exam = AddExam(t, secByLabel[label], "SCI", rohan, "Class Test", "Chemical reactions, acids and metals quiz", rules,
                At(new(2026, 12, 9), 9), At(new(2026, 12, 11), 20), 20, chemistry, 2m, 0m,
                label == "10A" ? ExamStatus.Closed : ExamStatus.Published, At(new(2026, 12, 4), 16), admin, At(new(2026, 12, 5), 10));
            Attempts(exam, secByLabel[label], 0.9);
        }

        var grammar = AddExam(t, secByLabel["9A"], "ENG", sneha, "Class Test", "Grammar quiz: tenses, voice and articles", rules,
            At(new(2026, 12, 3), 10), At(new(2026, 12, 4), 20), 15, Questions(bank, "ENG", 0).Take(8).ToList(), 1m, 0m, ExamStatus.Closed,
            At(new(2026, 11, 30), 15), admin, At(new(2026, 12, 1), 9));
        Attempts(grammar, secByLabel["9A"], 0.9);

        var fractions = AddExam(t, secByLabel["6A"], "MATH", vikas, "Class Test", "Fractions, decimals and integers quiz", rules,
            At(new(2026, 11, 26), 10), At(new(2026, 11, 27), 20), 20, Questions(bank, "MATH", 6), 2m, 0m, ExamStatus.Closed,
            At(new(2026, 11, 23), 16), admin, At(new(2026, 11, 24), 11));
        Attempts(fractions, secByLabel["6A"], 0.9);

        // Written answers still waiting for Rohan Patil to check.
        var lightQuestions = Questions(bank, "SCI", 10, PromptHas("mirror", "lens"))
            .Concat(bank.Where(b => b.Source.Subject == "SCI" && b.Source.Type == QuestionType.ShortAnswer)).ToList();
        var light = AddExam(t, secByLabel["10B"], "SCI", rohan, "Class Test", "Light: reflection and refraction",
            rules + " Two questions need short written answers; your teacher will check them.",
            At(new(2026, 12, 22), 9), At(new(2026, 12, 24), 20), 25, lightQuestions, 2m, 0m, ExamStatus.Published,
            At(new(2026, 12, 18), 16), admin, At(new(2026, 12, 19), 10));
        Attempts(light, secByLabel["10B"], 0.88, gradeWritten: false);

        // Open right now for 9A (Aarav hasn't taken it yet).
        var live = AddExam(t, secByLabel["9A"], "MATH", priya, "Class Test", "Maths practice test: mixed chapters",
            "10 questions, 2 marks each. You get 30 minutes once you start. The test is open until Wednesday 8 pm.",
            At(today, 8), At(today.AddDays(2), 20), 30, Questions(bank, "MATH", 9, PromptLacks("triangle", "mean")), 2m, 0m, ExamStatus.Published,
            At(today.AddDays(-3), 18), admin, At(today.AddDays(-2), 11));
        Attempts(live, secByLabel["9A"], 0.4, skip: aarav);

        // Coming up, waiting for approval, and a draft.
        AddExam(t, secByLabel["10A"], "MATH", priya, "Class Test", "Maths class test: algebra, coordinate geometry and trigonometry", rules,
            At(new(2027, 1, 5), 10), At(new(2027, 1, 6), 20), 30, Questions(bank, "MATH", 10), 2m, 0m, ExamStatus.Published,
            At(today.AddDays(-5), 17), admin, At(today.AddDays(-4), 10));
        AddExam(t, secByLabel["10B"], "SCI", rohan, "Class Test", "Electricity quiz", rules,
            At(new(2027, 1, 7), 10), At(new(2027, 1, 8), 18), 20, Questions(bank, "SCI", 10, PromptHas("Ohm", "resist", "kilowatt", "heating effect", "bulb")),
            2m, 0m, ExamStatus.Published, At(today.AddDays(-3), 16), admin, At(today.AddDays(-2), 9, 30));
        AddExam(t, secByLabel["8A"], "SCI", swati, "Class Test", "Microorganisms quiz", rules,
            At(new(2027, 1, 6), 11), At(new(2027, 1, 7), 17), 20, Questions(bank, "SCI", 8, PromptLacks("fossil")), 2m, 0m, ExamStatus.PendingApproval,
            At(today.AddDays(-2), 19), null, null);
        AddExam(t, secByLabel["8B"], "MATH", swati, "Class Test", "Mensuration practice test", rules,
            At(new(2027, 1, 12), 10), At(new(2027, 1, 13), 18), 25, Questions(bank, "MATH", 8), 2m, 0m, ExamStatus.Draft,
            At(today.AddDays(-1), 20), null, null);

        await FlushAsync(ct);
    }

    private async Task SeedSchoolMaterialsAsync(TenantCtx t, CancellationToken ct)
    {
        DateTime DaysAgo(int from, int to, int h1 = 14, int h2 = 18) => AtRandom(ShiftToWorkingDay(t, today.AddDays(-Between(from, to)), -1), h1, h2);

        foreach (var sec in t.Sections)
        {
            foreach (var subject in new[] { "MATH", "SCI" })
            {
                var teacher = t.TeacherOf[(sec.Id, subject)];
                var chapters = ChaptersFor(t, sec, subject);
                var idx = ChapterIndexAt(t, chapters.Length, today);
                if (idx > 0)
                    await AddPdfMaterialAsync(t, sec, subject, teacher, chapters[idx - 1], DaysAgo(24, 34), true, ct);
                var latest = await AddPdfMaterialAsync(t, sec, subject, teacher, chapters[idx], DaysAgo(2, 8), !(subject == "SCI" && sec.Grade == 10), ct);
                if (sec.Label is "9A" or "10A")
                    Audit(t, teacher.UserId, "STUDY_MATERIAL_ADDED", nameof(StudyMaterial), latest.Id, new { latest.Title, Section = $"Grade {sec.Grade} {sec.Name}" }, latest.CreatedAtUtc);
                AddNoteMaterial(t, sec, subject, teacher,
                    subject == "MATH" ? $"Revision checklist: {chapters[idx]}" : $"Key terms to learn: {chapters[idx]}",
                    subject == "MATH" ? MathChecklist : ScienceKeyTerms, DaysAgo(1, 12, 15, 20));
            }

            var english = t.TeacherOf[(sec.Id, "ENG")];
            await AddPdfMaterialAsync(t, sec, "ENG", english, "Writing formats", DaysAgo(30, 45), true, ct, "Writing formats: letter, notice, diary entry and article");
            AddNoteMaterial(t, sec, "ENG", english, "Reading list: short stories", ReadingList, DaysAgo(5, 20, 15, 20));

            var hindi = HindiNotes[(sec.Grade + (sec.Name == "B" ? 1 : 0)) % HindiNotes.Length];
            AddNoteMaterial(t, sec, "HINDI", t.TeacherOf[(sec.Id, "HINDI")], hindi.Title, hindi.Text, DaysAgo(4, 25));
            var marathi = MarathiNotes[(sec.Grade + (sec.Name == "B" ? 2 : 0)) % MarathiNotes.Length];
            AddNoteMaterial(t, sec, "MAR", t.TeacherOf[(sec.Id, "MAR")], marathi.Title, marathi.Text, DaysAgo(4, 25));

            foreach (var subject in new[] { "HIST", "GEO", "COMP" })
            {
                var teacher = t.TeacherOf[(sec.Id, subject)];
                var chapters = ChaptersFor(t, sec, subject);
                var chapter = chapters[ChapterIndexAt(t, chapters.Length, today)];
                if (subject != "GEO" && sec.Grade >= 8)
                    await AddPdfMaterialAsync(t, sec, subject, teacher, chapter, DaysAgo(3, 15), true, ct);
                else if (subject == "GEO")
                    AddNoteMaterial(t, sec, subject, teacher, $"Map work: {chapter}",
                        "Practise marking the places and features from this chapter on an outline map. Use a pencil, write names neatly, and add a key for the symbols you use.", DaysAgo(3, 20));
                else if (subject == "HIST")
                    AddNoteMaterial(t, sec, subject, teacher, $"Chapter summary: {chapter}",
                        "Read the chapter and note the main people, places and dates. Make a flow chart of the key events, and learn the new words given at the end of the chapter.", DaysAgo(3, 20));
                else
                    AddNoteMaterial(t, sec, subject, teacher, $"Lab steps: {chapter}",
                        "Follow the steps shown in the lab. Save your work in your class folder with your name and roll number, and write the steps in your practical file.", DaysAgo(3, 20));
            }
            await FlushIfBigAsync(ct);
        }
    }

    private async Task SeedSchoolNoticesAsync(TenantCtx t, Dictionary<string, Sec> secByLabel, Dictionary<int, ClassRoom> classByGrade, Stu aarav, Stu ananya, CancellationToken ct)
    {
        var students = t.Students.Select(s => s.UserId).ToList();
        var parents = t.ParentUsers.Select(p => p.UserId).Distinct().ToList();
        var teachers = t.Teachers.Select(x => x.UserId).ToList();
        var everyone = students.Concat(parents).Concat(teachers).Distinct().ToList();
        var studentsAndParents = students.Concat(parents).Distinct().ToList();
        List<Guid> OfGrades(params int[] grades) => t.Students.Where(s => grades.Contains(s.Section.Grade)).SelectMany(s => s.Parents.Select(p => p.UserId).Append(s.UserId)).Distinct().ToList();
        List<Guid> OfSection(string label) => secByLabel[label].Students.SelectMany(s => s.Parents.Select(p => p.UserId).Append(s.UserId)).Distinct().ToList();
        var demo = new List<Guid> { aarav.UserId, ananya.UserId, t.Teachers[0].UserId, t.AdminUserId };
        demo.AddRange(aarav.Parents.Select(p => p.UserId));
        demo.AddRange(ananya.Parents.Select(p => p.UserId));

        var all = new[] { (NoticeTargetType.All, (string?)null) };
        var toStudentsAndParents = new[] { (NoticeTargetType.Role, (string?)RoleCodes.Student), (NoticeTargetType.Role, (string?)RoleCodes.Parent) };
        (NoticeTargetType, string?)[] Classes(params int[] grades) => grades.Select(g => (NoticeTargetType.Class, (string?)classByGrade[g].Id.ToString())).ToArray();
        var admin = t.AdminUserId;

        // The base seed's welcome notice: date it to the week before school reopened.
        var welcome = await db.Notices.FirstOrDefaultAsync(n => n.Title.StartsWith("Welcome"), ct);
        if (welcome is not null)
        {
            welcome.PublishedAtUtc = At(new DateOnly(2026, 6, 12), 10);
            welcome.CreatedAtUtc = welcome.PublishedAtUtc;
            welcome.IsPinned = false;
            welcome.Body = "Welcome back! School reopens on Monday 15 June at 8:30 am. Timetables, fee dates and homework are all in ClassDesk.";
            foreach (var uid in everyone.Where(_ => Chance(0.88)))
                Add(new NoticeRead { NoticeId = welcome.Id, UserId = uid, ReadAtUtc = welcome.PublishedAtUtc.AddMinutes(rng.Next(30, 60 * 60)) });
        }

        AddNotice(t, admin, "Monsoon safety and school bus timings",
            "Please send children with a raincoat and a spare pair of socks. On days of very heavy rain, buses may run 15–20 minutes late. We will message you if the school has to close.",
            At(new DateOnly(2026, 6, 24), 9, 30), false, all, everyone, demo);
        AddNotice(t, admin, "Unit test 1 from Monday 20 July",
            "Unit test 1 runs from Monday 20 July to Friday 24 July in the first two periods. The syllabus for each subject is in the study material section.",
            At(new DateOnly(2026, 7, 8), 11), false, toStudentsAndParents, studentsAndParents, demo);
        AddNotice(t, admin, "Independence Day celebration",
            "Flag hoisting on Saturday 15 August at 7:30 am in the school ground, followed by a cultural programme. Students should come in full uniform. Parents are welcome.",
            At(new DateOnly(2026, 8, 10), 10), false, all, everyone, demo);
        AddNotice(t, admin, "Ganeshotsav holidays",
            "School will remain closed on Monday 14 September (Ganesh Chaturthi) and Friday 25 September (Anant Chaturdashi).",
            At(new DateOnly(2026, 9, 8), 12), false, all, everyone, demo);
        AddNotice(t, admin, "Mid-term exam timetable",
            "Mid-term exams run from Monday 5 October to Wednesday 14 October. The subject-wise timetable is on the class notice board. School ends at 12:30 pm on exam days.",
            At(new DateOnly(2026, 9, 21), 10), false, toStudentsAndParents, studentsAndParents, demo);
        AddNotice(t, admin, "Mid-term results are out",
            "Mid-term marks are now in ClassDesk under Marks. Class teachers will talk about each child's progress at the parent–teacher meeting.",
            At(new DateOnly(2026, 10, 28), 16), false, all, everyone, demo);
        AddNotice(t, admin, "Diwali vacation",
            "Diwali vacation is from Thursday 5 November to Saturday 14 November. School reopens on Monday 16 November. Happy Diwali!",
            At(new DateOnly(2026, 10, 30), 13), false, all, everyone, demo);
        AddNotice(t, admin, "Saturday online revision classes for Grade 10",
            "Grade 10 students will have online revision classes in Maths and Science on Saturdays from 10 am. Join them in ClassDesk when the class starts.",
            At(new DateOnly(2026, 11, 20), 15), false, Classes(10), OfGrades(10), demo);
        AddNotice(t, admin, "Library: return borrowed books by 31 December",
            "Please return or renew all library books by Thursday 31 December for the yearly stock check.",
            At(new DateOnly(2026, 12, 15), 11), false, new[] { (NoticeTargetType.Role, (string?)RoleCodes.Student) }, students, demo);
        AddNotice(t, admin, "Video parent–teacher meetings for Grades 9 and 10",
            "Class teachers will hold short video meetings with parents of Grades 9 and 10 between 28 December and 9 January. You will get a message in ClassDesk with your time, and you can join from the app.",
            At(new DateOnly(2026, 12, 18), 12), false, Classes(9, 10), OfGrades(9, 10), demo);
        AddNotice(t, t.AccountantUserId, "Quarter 4 fee invoices are ready",
            "Quarter 4 (January–March) fee invoices are now in ClassDesk. Please pay by Friday 15 January — online, by UPI, or at the fees counter (9:30 am to 1:30 pm).",
            At(new DateOnly(2026, 12, 21), 10, 30), true, new[] { (NoticeTargetType.Role, (string?)RoleCodes.Parent) }, parents, demo);
        AddNotice(t, admin, "Annual Sports Day on Monday 11 January",
            "Annual Sports Day will be held on Monday 11 January at the school ground from 8 am. House practice continues in PE periods. Parents are invited.",
            At(new DateOnly(2026, 12, 21), 12), true, all, everyone, demo);
        AddNotice(t, admin, "Science exhibition: send your project ideas",
            "The inter-school science exhibition is on Friday 22 January. Give your one-page project idea to your science teacher by Friday 8 January.",
            At(new DateOnly(2026, 12, 22), 11), false, Classes(8, 9), OfGrades(8, 9), demo);
        AddNotice(t, admin, "Republic Day celebration",
            "Republic Day flag hoisting on Tuesday 26 January at 8 am. Students in the march-past should report by 7:30 am.",
            At(new DateOnly(2026, 12, 24), 10), false, all, everyone, demo);
        AddNotice(t, admin, "Staff meeting on Saturday 2 January",
            "All teachers: staff meeting on Saturday 2 January at 10 am in the conference room. Agenda: unit test 2 plan, Sports Day duties and the Grade 10 pre-board timetable.",
            At(new DateOnly(2026, 12, 26), 9), false, new[] { (NoticeTargetType.Role, (string?)RoleCodes.Teacher) }, teachers, demo);
        AddNotice(t, t.Teachers[0].UserId, "9A: bring your geometry box tomorrow",
            "Please bring your geometry box and two sheets of graph paper tomorrow. We will draw circles and tangents in the maths period.",
            NotAfterNow(At(today, 7, 50), 30), false, new[] { (NoticeTargetType.Section, (string?)secByLabel["9A"].Id.ToString()) }, OfSection("9A"), demo);
    }

    private void SeedSchoolCalendar(TenantCtx t)
    {
        var planned = At(new DateOnly(2026, 4, 6), 11);
        foreach (var (from, to, name) in SchoolHolidays)
            AddEvent(t, name, name == "Diwali vacation" ? "School reopens on Monday 16 November." : null, CalendarEventType.Holiday, from, to, planned);

        AddEvent(t, "School reopens", "First day of classes for 2026-27.", CalendarEventType.Event, new(2026, 6, 15), new(2026, 6, 15), planned);
        AddEvent(t, "Unit test 1", "First two periods each day.", CalendarEventType.Exam, new(2026, 7, 20), new(2026, 7, 24), planned);
        AddEvent(t, "Teachers' Day celebration", null, CalendarEventType.Event, new(2026, 9, 5), new(2026, 9, 5), planned);
        AddEvent(t, "Mid-term exams", "School ends at 12:30 pm on exam days.", CalendarEventType.Exam, new(2026, 10, 5), new(2026, 10, 14), planned);
        AddEvent(t, "Parent–teacher meetings (Grades 9 and 10, by video)", "Class teachers book a time with each family in ClassDesk.", CalendarEventType.Event,
            new(2026, 12, 28), new(2027, 1, 9), At(new DateOnly(2026, 12, 18), 12));
        AddEvent(t, "Annual Sports Day", "From 8 am at the school ground.", CalendarEventType.Event, new(2027, 1, 11), new(2027, 1, 11), At(new DateOnly(2026, 12, 21), 12));
        AddEvent(t, "Pre-board exams (Grade 10)", null, CalendarEventType.Exam, new(2027, 1, 18), new(2027, 1, 22), planned);
        AddEvent(t, "Inter-school science exhibition", null, CalendarEventType.Event, new(2027, 1, 22), new(2027, 1, 22), At(new DateOnly(2026, 12, 22), 11));
        AddEvent(t, "Annual Day", "Cultural programme from 5 pm.", CalendarEventType.Event, new(2027, 2, 6), new(2027, 2, 6), planned);
        AddEvent(t, "Final exams", null, CalendarEventType.Exam, new(2027, 3, 1), new(2027, 3, 12), planned);
        Audit(t, t.AdminUserId, "CALENDAR_EVENT_CREATED", nameof(CalendarEvent), t.YearId, new { Title = "Annual Sports Day", StartDate = new DateOnly(2027, 1, 11) }, At(new DateOnly(2026, 12, 21), 12));
        Audit(t, t.AdminUserId, "CALENDAR_EVENT_CREATED", nameof(CalendarEvent), t.YearId, new { Title = "Inter-school science exhibition", StartDate = new DateOnly(2027, 1, 22) }, At(new DateOnly(2026, 12, 22), 11));
    }

    private void SeedSchoolLive(TenantCtx t, Dictionary<string, Sec> secByLabel, Dictionary<string, Tch> teacherByName, Stu aarav, Stu ananya, Stu kavya)
    {
        var priya = teacherByName["Priya Sharma"];
        var rohan = teacherByName["Rohan Patil"];
        var sneha = teacherByName["Sneha Joshi"];
        var anjali = teacherByName["Anjali Nair"];
        string[] mathTopics = ["Real numbers and polynomials", "Pair of linear equations", "Quadratic equations", "Arithmetic progressions", "Triangles", "Coordinate geometry"];
        string[] sciTopics = ["Chemical reactions and equations", "Acids, bases and salts", "Metals and non-metals", "Carbon and its compounds", "Life processes", "Control and coordination"];
        const string mathAgenda = "Revision of important board questions. Keep your notebook and the formula sheet ready.";
        const string sciAgenda = "Important diagrams, reactions and board questions from the chapter.";

        // Saturday revision classes for Grade 10 since 21 November.
        var saturday = new DateOnly(2026, 11, 21);
        for (var week = 0; saturday < today; week++, saturday = saturday.AddDays(7))
        {
            var booked = At(saturday.AddDays(-2), 17, Between(0, 50));
            var math = mathTopics[week % mathTopics.Length];
            var sci = sciTopics[week % sciTopics.Length];
            AddEndedOnlineClass(t, secByLabel["10A"], "MATH", priya, $"Board revision: {math}", mathAgenda, At(saturday, 10), 60, booked);
            AddEndedOnlineClass(t, secByLabel["10B"], "MATH", priya, $"Board revision: {math}", mathAgenda, At(saturday, 11, 15), 60, booked);
            if (saturday == new DateOnly(2026, 12, 26))
            {
                // Rohan Patil was unwell that weekend; both science classes moved to the next Saturday.
                var cancelledAt = At(saturday.AddDays(-1), 18, 20);
                foreach (var (label, start) in new[] { ("10B", At(saturday, 10)), ("10A", At(saturday, 11, 15)) })
                {
                    var sec = secByLabel[label];
                    var s = NewLive(t, LiveSessionKind.OnlineClass, $"Board revision: {sci}", sciAgenda, start, 60, rohan.UserId, rohan.Name, rohan, sec, "SCI", null, booked);
                    s.Status = LiveSessionStatus.Cancelled;
                    s.CancelReason = "Mr Patil is unwell. This class moves to Saturday 2 January.";
                    Add(s);
                    foreach (var st in sec.Students)
                        Notify(t, st.UserId, "Online class cancelled", $"The Science online class on {When(start)} was cancelled. {s.CancelReason}", cancelledAt, $"live:{s.Id:N}:cancelled:{st.UserId:N}");
                    Audit(t, rohan.UserId, "LIVE_SESSION_CANCELLED", nameof(LiveSession), s.Id, new { reason = s.CancelReason }, cancelledAt);
                }
            }
            else
            {
                AddEndedOnlineClass(t, secByLabel["10B"], "SCI", rohan, $"Board revision: {sci}", sciAgenda, At(saturday, 10), 60, booked);
                AddEndedOnlineClass(t, secByLabel["10A"], "SCI", rohan, $"Board revision: {sci}", sciAgenda, At(saturday, 11, 15), 60, booked);
            }
        }

        // Today and the coming days.
        AddScheduledOnlineClass(t, secByLabel["9A"], "MATH", priya, "Doubt-clearing class: Circles", "Bring your questions from Exercise 9.2 and 9.3.",
            StillAhead(today, 16), 45, At(today.AddDays(-2), 18, 10));
        var wednesday = NextDay(today, DayOfWeek.Wednesday);
        AddScheduledOnlineClass(t, secByLabel["9B"], "ENG", sneha, "Essay writing practice", "We will plan and write one essay together.", At(wednesday, 16), 45, nowUtc.AddHours(-3));
        var nextSaturday = NextDay(today, DayOfWeek.Saturday);
        var bookedSat = nowUtc.AddHours(-26);
        AddScheduledOnlineClass(t, secByLabel["10A"], "MATH", priya, "Board revision: Trigonometry", mathAgenda, At(nextSaturday, 10), 60, bookedSat);
        AddScheduledOnlineClass(t, secByLabel["10B"], "SCI", rohan, "Board revision: Carbon and its compounds", "Moved from Saturday 26 December. " + sciAgenda, At(nextSaturday, 10), 60, bookedSat);
        AddScheduledOnlineClass(t, secByLabel["10A"], "SCI", rohan, "Board revision: Carbon and its compounds", "Moved from Saturday 26 December. " + sciAgenda, At(nextSaturday, 11, 15), 60, bookedSat);
        AddScheduledOnlineClass(t, secByLabel["10B"], "MATH", priya, "Board revision: Trigonometry", mathAgenda, At(nextSaturday, 11, 15), 60, bookedSat);

        // Parent–teacher meetings.
        var lowAttendance = secByLabel["9A"].Students.OrderBy(s => s.AttendRate).First();
        AddMeeting(t, aarav, priya.UserId, priya.Name, priya, "Mid-term progress", "Mid-term marks, homework and the plan for the next term.",
            At(new DateOnly(2026, 12, 19), 11), 20, At(new DateOnly(2026, 12, 16), 17), LiveSessionStatus.Ended);
        AddMeeting(t, lowAttendance, t.AdminUserId, t.AdminName, null, "Attendance below 75%", "Reasons for the missed days and how to catch up.",
            At(new DateOnly(2026, 12, 12), 10, 30), 20, At(new DateOnly(2026, 12, 9), 12), LiveSessionStatus.Ended);
        AddMeeting(t, lowAttendance, priya.UserId, priya.Name, priya, "Attendance and missed classwork", "A plan to complete the missed classwork before unit test 2.",
            StillAhead(today, 17, 30), 15, nowUtc.AddHours(-22), LiveSessionStatus.Scheduled);
        AddMeeting(t, aarav, priya.UserId, priya.Name, priya, "Unit test 2 preparation", "Maths practice plan for the holidays and the unit test 2 syllabus.",
            At(wednesday, 17), 20, nowUtc.AddDays(-2), LiveSessionStatus.Scheduled);
        AddMeeting(t, ananya, sneha.UserId, sneha.Name, sneha, "Reading and writing progress", "Ananya's essays and the reading list for January.",
            At(nextSaturday, 12, 30), 20, nowUtc.AddHours(-30), LiveSessionStatus.Scheduled);
        AddMeeting(t, kavya, rohan.UserId, rohan.Name, rohan, "Science project and board exam plan", "The science exhibition project and a revision timetable.",
            At(ShiftToWorkingDay(t, NextDay(today, DayOfWeek.Monday)), 17, 30), 20, nowUtc.AddHours(-6), LiveSessionStatus.Scheduled);
        AddMeeting(t, Pick(secByLabel["10B"].Students), anjali.UserId, anjali.Name, anjali, "Social science marks", "Mid-term marks in History and Geography.",
            At(new DateOnly(2026, 12, 23), 16, 30), 20, At(new DateOnly(2026, 12, 18), 15), LiveSessionStatus.Cancelled, "The parent asked to move the meeting to January.");
    }

    private void SeedSchoolSubstitutions(TenantCtx t, Dictionary<string, Tch> teacherByName, Dictionary<string, Sec> secByLabel)
    {
        void Cancel(TimetableSlot slot, Lesson lesson, DateOnly day, string reason, DateTime at)
        {
            var record = new TimetableSubstitution
            {
                TenantId = t.TenantId, TimetableSlotId = slot.Id, SubstitutionDate = day, OriginalTeacherId = slot.TeacherId,
                Reason = reason, Status = SubstitutionStatus.Cancelled, AssignedByUserId = t.AdminUserId, CreatedAtUtc = at
            };
            Add(record);
            Audit(t, t.AdminUserId, "TIMETABLE_PERIOD_CANCELLED", nameof(TimetableSubstitution), record.Id,
                new { Date = day, Section = $"Grade {lesson.Section.Grade} {lesson.Section.Name}", Subject = t.SubjectNames[lesson.Subject], reason }, at);
        }

        void Cover(DateOnly day, Tch original, string reason, int cancelFirst, DateTime assignedAt)
        {
            if (!t.IsWorkingDay(day)) return;
            var dayIndex = DayIndex(day.DayOfWeek);
            var slots = t.SlotAt.Where(kv => kv.Key.Day == dayIndex && t.Grid[kv.Key].Teacher == original).OrderBy(kv => kv.Key.Period).ToList();
            var cancelled = 0;
            foreach (var (key, slot) in slots)
            {
                var lesson = t.Grid[key];
                if (cancelled < cancelFirst)
                {
                    cancelled++;
                    Cancel(slot, lesson, day, $"{original.Name} is on leave. Use the period for self-study.", assignedAt);
                    continue;
                }

                var busy = t.Grid.Where(g => g.Key.Day == dayIndex && g.Key.Period == key.Period).Select(g => g.Value.Teacher).ToHashSet();
                var free = t.Teachers.Where(x => x != original && !busy.Contains(x)).ToList();
                if (free.Count == 0) continue;
                var sameSubject = free.Where(x => t.TeacherOf.Any(kv => kv.Value == x && kv.Key.Subject == lesson.Subject)).ToList();
                var substitute = sameSubject.Count > 0 ? Pick(sameSubject) : Pick(free);
                var sub = new TimetableSubstitution
                {
                    TenantId = t.TenantId, TimetableSlotId = slot.Id, SubstitutionDate = day, OriginalTeacherId = original.Id,
                    SubstituteTeacherId = substitute.Id, Reason = reason, Status = SubstitutionStatus.Assigned,
                    AssignedByUserId = t.AdminUserId, CreatedAtUtc = assignedAt
                };
                Add(sub);
                Notify(t, substitute.UserId, "Substitution Assigned",
                    $"You are covering {lesson.Section.ClassName} {lesson.Section.Name} ({t.SubjectNames[lesson.Subject]}) on {day:yyyy-MM-dd} {slot.StartTime:HH\\:mm}–{slot.EndTime:HH\\:mm}.",
                    assignedAt, $"sub:{sub.Id}:{substitute.Id}:{RandomToken(12)}");
                Audit(t, t.AdminUserId, "TIMETABLE_SUBSTITUTION_ASSIGNED", nameof(TimetableSubstitution), sub.Id,
                    new { Date = day, Section = $"Grade {lesson.Section.Grade} {lesson.Section.Name}", Subject = t.SubjectNames[lesson.Subject], Substitute = substitute.Name }, assignedAt);
            }
        }

        var lastMonday = LastDay(today.AddDays(-1), DayOfWeek.Monday);
        Cover(lastMonday, teacherByName["Sneha Joshi"], "Attending a CBSE English workshop", 0, At(lastMonday.AddDays(-3), 16));
        Cover(today, teacherByName["Amit Bhosale"], "On leave (family function)", 1, NotAfterNow(At(today, 7, 40), 60));
        Cover(ShiftToWorkingDay(t, today.AddDays(1)), teacherByName["Rekha Tiwari"], "Medical appointment", 0, nowUtc.AddHours(-2));

        // A PE period later this week is cancelled while the ground is prepared for Sports Day.
        var pe = t.SlotAt.Where(kv => kv.Key.Section.Label == "8B" && t.Grid[kv.Key].Subject == "PE").OrderBy(kv => kv.Key.Day).FirstOrDefault();
        if (pe.Value is not null)
        {
            var day = today.AddDays(2);
            while (day.DayOfWeek != pe.Value.DayOfWeek || !t.IsWorkingDay(day)) day = day.AddDays(1);
            Cancel(pe.Value, t.Grid[pe.Key], day, "The ground is being prepared for Sports Day.", nowUtc.AddHours(-4));
        }
    }

    private void SeedSchoolDiscounts(TenantCtx t, Stu aarav, Stu kavya)
    {
        var march = At(new DateOnly(2026, 3, 25), 12);
        AddDiscount(t, aarav, DiscountKind.Sibling, DiscountValueType.Percent, 10m, 0,
            $"Sibling discount: sister {kavya.Name.Split(' ')[0]} studies in Grade {kavya.Section.Grade} {kavya.Section.Name}", ApprovalStatus.Approved, march);

        // The younger child of every other family with two children here.
        var families = t.Students.GroupBy(s => s.Parents[0].UserId).Where(g => g.Count() > 1 && !g.Contains(aarav)).ToList();
        foreach (var g in families)
        {
            var ordered = g.OrderByDescending(s => s.Section.Grade).ToList();
            var older = ordered[0];
            AddDiscount(t, ordered[^1], DiscountKind.Sibling, DiscountValueType.Percent, 10m, 0,
                $"Sibling discount: {older.Name.Split(' ')[0]} studies in Grade {older.Section.Grade} {older.Section.Name}", ApprovalStatus.Approved, march.AddHours(Between(1, 48)));
        }

        bool HasDiscount(Stu s) => t.AppliedDiscounts.Any(d => d.StudentId == s.Id);
        foreach (var grade in new[] { 7, 8, 9, 10 })
        {
            var top = t.Students.Where(s => s.Section.Grade == grade && s.Name != "Ananya Kulkarni" && !HasDiscount(s)).OrderByDescending(s => s.Ability).First();
            AddDiscount(t, top, DiscountKind.Scholarship, DiscountValueType.Percent, grade == 10 ? 50m : 25m, 0,
                $"Merit scholarship: first in Grade {grade - 1} last year", ApprovalStatus.Approved, march.AddDays(2));
        }

        var others = Shuffled(t.Students.Where(s => !HasDiscount(s) && s != kavya)).ToList();
        AddDiscount(t, others[0], DiscountKind.Concession, DiscountValueType.Fixed, 0, Money.FromMajor(2000), "Staff ward concession", ApprovalStatus.Approved, march.AddDays(3));
        AddDiscount(t, others[1], DiscountKind.Concession, DiscountValueType.Fixed, 0, Money.FromMajor(2000), "Staff ward concession", ApprovalStatus.Approved, march.AddDays(3));
        AddDiscount(t, others[2], DiscountKind.Concession, DiscountValueType.Percent, 50m, 0, "Request for a 50% concession (income documents not provided)", ApprovalStatus.Rejected, At(new DateOnly(2026, 10, 12), 12));
        AddDiscount(t, others[3], DiscountKind.Concession, DiscountValueType.Percent, 30m, 0,
            "The father lost his job in November; the family has asked for help with the Quarter 4 fees", ApprovalStatus.Pending, NotAfterNow(At(today.AddDays(-5), 12)));
        var newcomer = others.Skip(4).First(s => s.Section.Grade == 6);
        AddDiscount(t, newcomer, DiscountKind.Sibling, DiscountValueType.Percent, 10m, 0, "Sibling discount: brother joined Grade 8 this year", ApprovalStatus.Pending, NotAfterNow(At(today.AddDays(-4), 11)));
    }

    /// <summary>A family that paid the Quarter 4 fee twice by mistake; the accountant has asked for a refund.</summary>
    private void SeedSchoolRefund(TenantCtx t)
    {
        var paidTwice = t.Students.FirstOrDefault(s => s.PayMode == PaymentMode.Upi && !t.AppliedDiscounts.Any(d => d.StudentId == s.Id) &&
                                                       t.PaidOn.TryGetValue((s.Id, "Q4 Tuition"), out var d) && d < today);
        if (paidTwice is null) return;
        var day = t.PaidOn[(paidTwice.Id, "Q4 Tuition")];
        var amount = SchoolTuition(paidTwice.Section.Grade);
        var duplicate = AddPayment(t, paidTwice, amount, day, PaymentMode.Upi, null, advance: amount);
        var requested = NotAfterNow(At(day.AddDays(1), 12, 15));
        var refund = new Refund
        {
            TenantId = t.TenantId,
            PaymentId = duplicate.Id,
            AmountMinor = amount,
            Reason = "Paid the Quarter 4 fee twice by mistake (two UPI payments on the same day). Refund to the parent's bank account.",
            Status = RefundStatus.PendingApproval,
            InitiatedByUserId = t.AccountantUserId,
            CreatedAtUtc = requested
        };
        Add(refund);
        Audit(t, t.AccountantUserId, "REFUND_CREATED", nameof(Refund), refund.Id, new { refund.PaymentId, refund.AmountMinor, Status = refund.Status.ToString(), refund.Reason }, requested);
    }
}
