using System.Globalization;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.Finance;
using ClassDesk.Domain.Entities.Learning;
using ClassDesk.Domain.Entities.Live;
using ClassDesk.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Infrastructure.Persistence.Seeding;

/// <summary>Bright Minds Coaching (Mumbai): JEE and NEET batches for Grades 11 and 12 and a Class 10 foundation batch — 60 students and 5 faculty.</summary>
public sealed partial class DemoDataSeeder
{
    private static readonly (string Name, string Email, string Phone, string Code, string Qualification, DateOnly Joined)[] CoachingFacultySpecs =
    [
        ("Rakesh Gupta", "teacher2@brightminds.school", "+919850000102", "EMP-BM-02", "B.Tech., IIT Delhi", new DateOnly(2021, 5, 3)),
        ("Dr. Shalini Verma", "teacher3@brightminds.school", "+919850000103", "EMP-BM-03", "Ph.D. Chemistry, ICT Mumbai", new DateOnly(2019, 4, 15)),
        ("Sameer Khan", "teacher4@brightminds.school", "+919850000104", "EMP-BM-04", "M.Sc. Mathematics, University of Mumbai", new DateOnly(2022, 5, 2)),
        ("Dr. Pooja Menon", "teacher5@brightminds.school", "+919850000105", "EMP-BM-05", "Ph.D. Zoology, University of Mumbai", new DateOnly(2020, 5, 4)),
    ];

    private sealed record BatchSpec(string Label, int ClassOrder, string Name, string Track, bool Morning, string Room, string ClassTeacher, int Size);

    private static readonly BatchSpec[] CoachingBatches =
    [
        // Rooms are stored as plain numbers: the app shows them as "Room 1".
        new("11 JEE", 11, "Batch A (JEE)", "JEE", false, "1", "Nandini Rao", 14),
        new("11 NEET", 11, "Batch B (NEET)", "NEET", false, "2", "Dr. Pooja Menon", 12),
        new("12 JEE", 12, "Batch A (JEE)", "JEE", true, "1", "Rakesh Gupta", 12),
        new("12 NEET", 12, "Batch B (NEET)", "NEET", true, "2", "Dr. Shalini Verma", 10),
        new("10 Foundation", 10, "Batch A", "Foundation", false, "3", "Sameer Khan", 12),
    ];

    private static readonly (string Teacher, string Subject, string[] Batches)[] CoachingLoads =
    [
        ("Nandini Rao", "PHY", ["11 JEE", "11 NEET", "10 Foundation"]),
        ("Rakesh Gupta", "PHY", ["12 JEE", "12 NEET"]),
        ("Dr. Shalini Verma", "CHEM", ["11 JEE", "11 NEET", "12 JEE", "12 NEET", "10 Foundation"]),
        ("Sameer Khan", "MATH", ["11 JEE", "12 JEE", "10 Foundation"]),
        ("Dr. Pooja Menon", "BIO", ["11 NEET", "12 NEET", "10 Foundation"]),
    ];

    /// <summary>Grade 12 batches come before school (periods 1–2); Grade 11 and the foundation batch come after school (periods 3–4).</summary>
    private static readonly (TimeOnly Start, TimeOnly End)[] CoachingPeriods =
    [
        (new(7, 0), new(8, 30)), (new(8, 45), new(10, 15)), (new(16, 0), new(17, 30)), (new(17, 45), new(19, 15)),
    ];

    private static (string Title, string Text) CoachingNote(string subject, string chapter) => subject switch
    {
        "PHY" => ($"Formula sheet: {chapter}",
            "Write every formula from this chapter on one page with its units, and revise it before each DPP. Common mistakes: wrong units, a missing minus sign for direction, and mixing up degrees and radians."),
        "CHEM" => ($"Reactions and exceptions: {chapter}",
            "Make a one-page list of the important reactions, trends and exceptions in this chapter. Read the NCERT lines carefully — many questions come straight from them."),
        "MATH" => ($"Practice plan: {chapter}",
            "Solve 20 questions a day from this chapter: 10 from the module and 10 from previous years' papers. Time yourself and aim for about two minutes a question."),
        _ => ($"NCERT line by line: {chapter}",
            "Read the NCERT chapter twice and underline every definition and example. Draw the main diagrams with labels. Most NEET biology questions come straight from NCERT."),
    };

    private static string[] TrackSubjects(string track) => track switch
    {
        "JEE" => ["PHY", "CHEM", "MATH"],
        "NEET" => ["PHY", "CHEM", "BIO"],
        _ => ["PHY", "CHEM", "MATH", "BIO"],
    };

    private async Task SeedCoachingAsync(Guid tenantId, CancellationToken ct)
    {
        var t = new TenantCtx
        {
            TenantId = tenantId,
            IsSchool = false,
            InstituteName = "Bright Minds Coaching",
            AttendanceFrom = new DateOnly(2026, 6, 1),
            SyllabusEnd = new DateOnly(2027, 1, 30),
            InvoicePrefix = "BM-INV-",
            ReceiptPrefix = "BM-RCP-",
            NextInvoice = 1001,
            NextReceipt = 1001,
            PeriodTimes = CoachingPeriods
        };
        t.IsWorkingDay = d => d >= t.AttendanceFrom && d.DayOfWeek != DayOfWeek.Sunday && !InRanges(CoachingHolidays, d);
        BuildWorkingDays(t);
        var setupAt = At(new DateOnly(2026, 5, 4), 11);

        // ── Base seed: year and admin (a small institute: the admin also handles fees) ──
        var year = await db.AcademicYears.FirstAsync(y => y.IsActive, ct);
        t.YearId = year.Id;
        var admin = await db.Users.FirstAsync(u => u.Email == "admin@brightminds.school", ct);
        t.AdminUserId = admin.Id;
        t.AdminName = admin.FullName;
        t.AccountantUserId = admin.Id;

        await ClearBaseActivityAsync(t, ct);
        await LoadBandsAsync(t, ct);
        await BackdateBaseSeedAuditAsync(At(new DateOnly(2026, 5, 2), 9), ct);
        await BackdateBasePeopleAsync(At(new DateOnly(2026, 5, 2), 9, 30), ct);

        // ── Subjects, classes, exam types, fee heads ──
        var subjects = await db.Subjects.ToListAsync(ct);
        var bio = new Subject { TenantId = tenantId, Code = "BIO", Name = "Biology", CreatedAtUtc = setupAt };
        Add(bio);
        subjects.Add(bio);
        foreach (var s in subjects)
        {
            t.SubjectIds[s.Code] = s.Id;
            t.SubjectNames[s.Code] = s.Name;
        }

        var classes = (await db.ClassRooms.ToListAsync(ct)).ToDictionary(c => c.SortOrder);
        var foundation = new ClassRoom { TenantId = tenantId, Name = "Class 10 Foundation", SortOrder = 10, CreatedAtUtc = setupAt };
        Add(foundation);
        classes[10] = foundation;

        // Online practice tests get their own exam type, so they never overwrite the weekly mock marks.
        var examTypes = await db.ExamTypes.Where(e => e.AcademicYearId == year.Id).ToListAsync(ct);
        examTypes.First(e => e.Name == "Weekly Mock").WeightagePercent = 30m;
        var practice = new ExamType { TenantId = tenantId, AcademicYearId = year.Id, Name = "Practice Test", WeightagePercent = 10m, SortOrder = 3, CreatedAtUtc = setupAt };
        Add(practice);
        examTypes.Add(practice);
        foreach (var e in examTypes) t.ExamTypeIds[e.Name] = e.Id;
        foreach (var head in await db.FeeHeads.ToListAsync(ct)) t.FeeHeadIds[head.Code] = head.Id;

        // ── Faculty ──
        var baseTeacher = await db.Teachers.FirstAsync(ct);
        t.Teachers.Add(new Tch { Id = baseTeacher.Id, UserId = baseTeacher.UserId, Name = baseTeacher.FullName });
        foreach (var spec in CoachingFacultySpecs)
        {
            var user = NewUser(tenantId, spec.Name, spec.Email, spec.Phone, RoleCodes.Teacher, setupAt);
            var teacher = new Teacher
            {
                TenantId = tenantId,
                UserId = user.Id,
                EmployeeCode = spec.Code,
                FullName = spec.Name,
                Qualification = spec.Qualification,
                JoinedOn = spec.Joined,
                IsActive = true,
                CreatedAtUtc = setupAt
            };
            Add(teacher);
            t.Teachers.Add(new Tch { Id = teacher.Id, UserId = user.Id, Name = spec.Name });
        }
        var facultyByName = t.Teachers.ToDictionary(x => x.Name);

        // ── Batches ──
        var baseSections = await db.Sections.ToListAsync(ct);
        foreach (var spec in CoachingBatches)
        {
            var cls = classes[spec.ClassOrder];
            var classTeacher = facultyByName[spec.ClassTeacher];
            var entity = spec.Name == "Batch A (JEE)" ? baseSections.FirstOrDefault(s => s.ClassRoomId == cls.Id) : null;
            if (entity is null)
            {
                entity = new Section { TenantId = tenantId, ClassRoomId = cls.Id, Name = spec.Name, Capacity = 30, ClassTeacherId = classTeacher.Id, CreatedAtUtc = setupAt };
                Add(entity);
            }
            else
            {
                entity.Name = spec.Name;
                entity.ClassTeacherId = classTeacher.Id;
            }

            var sec = new Sec
            {
                Id = entity.Id, ClassRoomId = cls.Id, Grade = spec.ClassOrder, ClassName = cls.Name, Name = spec.Name, Label = spec.Label,
                Room = spec.Room, Track = spec.Track, Morning = spec.Morning, ClassTeacher = classTeacher
            };
            sec.Subjects.AddRange(TrackSubjects(spec.Track));
            t.Sections.Add(sec);
        }
        var batchByLabel = t.Sections.ToDictionary(s => s.Label);

        var csId = (await db.ClassSubjects.Where(cs => cs.AcademicYearId == year.Id).ToListAsync(ct))
            .ToDictionary(cs => (cs.ClassRoomId, cs.SubjectId), cs => cs.Id);
        foreach (var cls in classes.Values.OrderBy(c => c.SortOrder))
        {
            foreach (var code in new[] { "PHY", "CHEM", "MATH", "BIO" })
            {
                var key = (cls.Id, t.SubjectIds[code]);
                if (csId.ContainsKey(key)) continue;
                var cs = new ClassSubject { AcademicYearId = year.Id, ClassRoomId = cls.Id, SubjectId = key.Item2, DefaultMaxMarks = 100m, DefaultPassMarks = 35m, CreatedAtUtc = setupAt };
                Add(cs);
                csId[key] = cs.Id;
            }
        }

        foreach (var (teacherName, subject, labels) in CoachingLoads)
        {
            var teacher = facultyByName[teacherName];
            foreach (var label in labels)
            {
                var sec = batchByLabel[label];
                Add(new TeacherSubjectAssignment { AcademicYearId = year.Id, TeacherId = teacher.Id, SectionId = sec.Id, ClassSubjectId = csId[(sec.ClassRoomId, t.SubjectIds[subject])], CreatedAtUtc = setupAt });
                t.TeacherOf[(sec.Id, subject)] = teacher;
            }
        }
        await FlushAsync(ct);

        // ── Students and parents ──
        var admissionNext = await SeedCoachingStudentsAsync(t, setupAt, ct);
        var riya = t.Students.First(s => s.Name == "Riya Shah");

        // ── Timetable: Monday to Saturday; Grade 12 in the morning, the rest in the evening ──
        List<Lesson> LessonsFor(IEnumerable<Sec> secs) => secs
            .SelectMany(sec => sec.Subjects.SelectMany(subject => Enumerable.Repeat(new Lesson(sec, subject, t.TeacherOf[(sec.Id, subject)]), sec.Track == "Foundation" ? 3 : 4)))
            .ToList();
        var grid = new Dictionary<(Sec Section, int Day, int Period), Lesson>(BuildTimetable(LessonsFor(t.Sections.Where(s => s.Morning)), 6, 2, _ => 1));
        foreach (var ((sec, day, period), lesson) in BuildTimetable(LessonsFor(t.Sections.Where(s => !s.Morning)), 6, 2, _ => 1))
            grid[(sec, day, period + 2)] = lesson;
        AddTimetableSlots(t, grid, (_, p) => CoachingPeriods[p], l => l.Section.Room);
        await FlushAsync(ct);

        // ── Leave requests, then attendance since 1 June (evening batches are marked after 4 pm) ──
        SeedCoachingLeaves(t, riya, batchByLabel);
        await SeedDailyAttendanceAsync(t, (_, _) => false, sec => sec.Morning ? new TimeOnly(7, 5) : new TimeOnly(16, 5), ct);
        await FlushAsync(ct);

        // ── Marks: the latest weekly mock (last Sunday) and Grand Test 3 (13 December) ──
        var mockDay = LastDay(today.AddDays(-1), DayOfWeek.Sunday);
        var mockRemark = $"Weekly Mock ({mockDay.ToString("d MMM", CultureInfo.InvariantCulture)})";
        var grandDay = new DateOnly(2026, 12, 13);
        decimal MaxFor(Sec sec, string subject, bool grand) => sec.Track switch
        {
            "NEET" => subject == "BIO" ? 360m : 180m,
            "Foundation" => grand ? 100m : 50m,
            _ => 100m
        };
        foreach (var sec in t.Sections)
        {
            foreach (var subject in sec.Subjects)
            {
                var teacher = t.TeacherOf[(sec.Id, subject)];
                var mockAt = NotAfterNow(AtRandom(mockDay, 17, 21));
                var grandAt = AtRandom(grandDay.AddDays(Between(1, 2)), 13, 16);
                var mockMax = MaxFor(sec, subject, false);
                var grandMax = MaxFor(sec, subject, true);
                foreach (var st in sec.Students)
                {
                    var mockAbsent = Chance(0.03 + (1 - st.AttendRate) * 0.4);
                    SetMark(t, t.ExamTypeIds["Weekly Mock"], st, subject, ScoreFor(st, subject, mockMax, -6, 10), mockMax, teacher.UserId, mockAt,
                        mockAbsent ? "Absent" : mockRemark, mockAbsent);
                    var grandAbsent = Chance(0.015);
                    SetMark(t, t.ExamTypeIds["Grand Test"], st, subject, ScoreFor(st, subject, grandMax, -4, 9), grandMax, teacher.UserId, grandAt,
                        grandAbsent ? "Absent" : "Grand Test 3 (13 Dec)", grandAbsent);
                }
                Audit(t, teacher.UserId, "MARKS_SAVED", nameof(MarkEntry), sec.Id,
                    new { ExamType = "Weekly Mock", Subject = t.SubjectNames[subject], Section = $"{sec.ClassName} {sec.Name}", Count = sec.Students.Count }, mockAt);
            }
        }

        // ── Online practice tests ──
        await SeedCoachingExamsAsync(t, batchByLabel, facultyByName, riya, ct);

        // ── DPPs (daily practice problems) and study material ──
        await SeedHomeworkAsync(t, sec => sec.Subjects.Select(subject => new HomeworkPlan(subject, 4, 20m)), ct);
        await FlushAsync(ct);
        foreach (var sec in t.Sections)
        {
            foreach (var subject in sec.Subjects)
            {
                var teacher = t.TeacherOf[(sec.Id, subject)];
                var chapters = ChaptersFor(t, sec, subject);
                var idx = ChapterIndexAt(t, chapters.Length, today);
                var pdf = await AddPdfMaterialAsync(t, sec, subject, teacher, chapters[idx], AtRandom(ShiftToWorkingDay(t, today.AddDays(-Between(2, 9)), -1), 11, 15), true, ct);
                if (sec.Label == "11 JEE")
                    Audit(t, teacher.UserId, "STUDY_MATERIAL_ADDED", nameof(StudyMaterial), pdf.Id, new { pdf.Title, Section = $"{sec.ClassName} {sec.Name}" }, pdf.CreatedAtUtc);
                var (title, text) = CoachingNote(subject, chapters[Math.Max(0, idx - 1)]);
                AddNoteMaterial(t, sec, subject, teacher, title, text, AtRandom(ShiftToWorkingDay(t, today.AddDays(-Between(10, 25)), -1), 11, 15));
            }
        }
        await FlushAsync(ct);

        // ── Notices and calendar ──
        await SeedCoachingNoticesAsync(t, batchByLabel, classes, riya, ct);
        SeedCoachingCalendar(t);
        await FlushAsync(ct);

        // ── Online classes and parent–teacher meetings ──
        SeedCoachingLive(t, batchByLabel, facultyByName, riya);
        await FlushAsync(ct);

        // ── Fees ──
        SeedCoachingDiscounts(t, riya);
        IReadOnlyList<InstalmentPlan> CoachingPlans(Sec sec)
        {
            var small = sec.Track == "Foundation";
            return new List<InstalmentPlan>
            {
                new("Term 1 Fee", "TUITION", Money.FromMajor(small ? 20000 : 60000), new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 1), 1),
                new("Study Material", "MATERIAL", Money.FromMajor(small ? 4000 : 8000), new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 1), 2),
                new("Term 2 Fee", "TUITION", Money.FromMajor(small ? 15000 : 50000), new DateOnly(2026, 9, 15), new DateOnly(2026, 9, 1), 3),
                new("Term 3 Fee", "TUITION", Money.FromMajor(small ? 10000 : 40000), new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 1), 4),
            };
        }
        await SeedFeesAsync(t, CoachingPlans, ct);
        await FlushAsync(ct);

        foreach (var cls in classes.Values.OrderBy(c => c.SortOrder))
        {
            var group = t.Students.Where(s => s.Section.ClassRoomId == cls.Id).ToList();
            if (group.Count == 0) continue;
            foreach (var plan in CoachingPlans(group[0].Section))
                Audit(t, t.AdminUserId, "INVOICES_GENERATED", nameof(Invoice), cls.Id,
                    new { generated = group.Count, skipped = 0, totalBilled = plan.AmountMinor * group.Count }, At(plan.Issue, 11, Between(0, 30)));
        }

        await FinishTenantAsync(t, admissionNext, ct);
    }

    private Stu NewCoachingStu(Guid id, Guid userId, string name, Gender gender, Sec sec)
    {
        var st = NewStu(id, userId, name, gender, sec);
        st.Ability = Math.Clamp(Gaussian(63, 12), 32, 96);
        var r = rng.NextDouble();
        st.AttendRate = r < 0.06 ? 0.6 + rng.NextDouble() * 0.12 : r < 0.22 ? 0.78 + rng.NextDouble() * 0.1 : 0.88 + rng.NextDouble() * 0.1;
        var p = rng.NextDouble();
        st.PayStyle = p < 0.7 ? 0 : p < 0.88 ? 1 : p < 0.96 ? 2 : 3;
        var m = rng.NextDouble();
        st.PayMode = m < 0.4 ? PaymentMode.Upi : m < 0.7 ? PaymentMode.Razorpay : m < 0.85 ? PaymentMode.BankTransfer : m < 0.95 ? PaymentMode.Cheque : PaymentMode.Cash;
        st.EarlyPayer = Chance(0.25);
        return st;
    }

    /// <summary>Keeps Riya and Kabir, fills the five batches to 60 students, and gives every student a parent account.</summary>
    private async Task<long> SeedCoachingStudentsAsync(TenantCtx t, DateTime setupAt, CancellationToken ct)
    {
        var baseStudents = await db.Students.OrderBy(s => s.AdmissionNumber).ToListAsync(ct);
        var enrollments = await db.StudentEnrollments.Where(e => e.AcademicYearId == t.YearId).ToListAsync(ct);
        var baseParents = await db.Parents.ToListAsync(ct);
        var parentIds = baseParents.Select(p => p.Id).ToList();
        var parentUserIds = baseParents.Select(p => p.UserId).ToList();
        var links = await db.ParentStudents.Where(l => parentIds.Contains(l.ParentId)).ToListAsync(ct);
        var phones = await db.Users.Where(u => parentUserIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Phone ?? string.Empty, ct);

        string NewAddress()
        {
            var (area, pin) = Pick(DemoContent.MumbaiAreas);
            return $"Flat {Between(1, 14)}0{Between(1, 4)}, {Pick(DemoContent.Societies)}, {area}, Mumbai {pin}";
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
        var parentNo = 2;

        // The base seed dated these two admissions to a few days before it ran; they were the first of the year.
        var firstAdmissions = new[] { new DateOnly(2026, 4, 10), new DateOnly(2026, 4, 11) };
        var k = 0;
        foreach (var s in baseStudents)
        {
            var enrollment = enrollments.First(e => e.StudentId == s.Id);
            var sec = t.Sections.First(x => x.Id == enrollment.SectionId);
            var st = NewCoachingStu(s.Id, s.UserId, s.FullName, s.Gender, sec);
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
                    $"parent{parentNo}@brightminds.school", $"+91985300{parentNo:D4}", setupAt);
                parentNo++;
                Add(new ParentStudent { ParentId = family.ParentId, StudentId = s.Id, IsPrimaryContact = true });
            }

            s.AdmittedOn = firstAdmissions[Math.Min(k++, firstAdmissions.Length - 1)];
            s.Address = family.Address;
            s.EmergencyContact = family.ParentPhone;
            s.DateOfBirth ??= RandomDate(new DateOnly(2009, 6, 1), new DateOnly(2010, 5, 31));
            family.Children.Add(st);
            st.Parents.Add((family.ParentUserId, family.ParentName));
            sec.Students.Add(st);
            t.Students.Add(st);
        }

        var riya = t.Students.First(x => x.Name == "Riya Shah");
        riya.Ability = 80;
        riya.AttendRate = 0.96;
        riya.PayStyle = 0;
        riya.PayMode = PaymentMode.Razorpay;
        riya.EarlyPayer = true;
        riya.MakeShowcase(rng);
        var kabir = t.Students.FirstOrDefault(x => x.Name == "Kabir Malhotra");
        if (kabir is not null)
        {
            kabir.Ability = 70;
            kabir.AttendRate = 0.9;
            kabir.PayStyle = 1;
            kabir.PayMode = PaymentMode.Upi;
        }

        var sizes = CoachingBatches.ToDictionary(b => b.Label, b => b.Size);
        var newFamilies = new List<Family>();
        var created = new List<(Student Entity, DateOnly Admitted, bool LastYear)>();
        var studentNo = 3;
        foreach (var sec in t.Sections)
        {
            var existing = sec.Students.Count;
            var batch = new List<(Student Entity, Stu Info)>();
            for (var i = existing; i < sizes[sec.Label]; i++)
            {
                Family? family = null;
                if (Chance(0.04))
                {
                    var options = newFamilies.Where(f => f.Children.Count == 1 && f.Children[0].Section.Grade != sec.Grade).ToList();
                    if (options.Count > 0) family = Pick(options);
                }

                var pool = family?.Pool ?? PickPool();
                var gender = Chance(sec.Track == "NEET" ? 0.6 : 0.4) ? Gender.Female : Gender.Male;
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
                    family = NewFamily(t, pool, full.Split(' ')[^1], NewAddress(), $"parent{parentNo}@brightminds.school", $"+91985300{parentNo:D4}", setupAt);
                    parentNo++;
                    newFamilies.Add(family);
                }

                // Grade 12 students joined the two-year programme last year.
                var lastYear = sec.Grade == 12;
                var admitted = lastYear
                    ? RandomDate(new DateOnly(2025, 4, 10), new DateOnly(2025, 5, 30))
                    : RandomDate(new DateOnly(2026, 4, 13), new DateOnly(2026, 5, 29));
                var createdAt = At(admitted < new DateOnly(2026, 5, 4) ? new DateOnly(2026, 5, 4) : admitted, 12, Between(0, 50));
                var user = NewUser(t.TenantId, full, $"student{studentNo}@brightminds.school", $"+91985100{studentNo:D4}", RoleCodes.Student, createdAt);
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

                var st = NewCoachingStu(entity.Id, user.Id, full, gender, sec);
                if (family.Children.Count > 0)
                {
                    st.PayStyle = family.Children[0].PayStyle;
                    st.PayMode = family.Children[0].PayMode;
                    st.EarlyPayer = family.Children[0].EarlyPayer;
                }
                st.Parents.Add((family.ParentUserId, family.ParentName));
                family.Children.Add(st);
                batch.Add((entity, st));
                created.Add((entity, admitted, lastYear));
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

        var serial = 1001;
        foreach (var x in created.Where(x => x.LastYear).OrderBy(x => x.Admitted))
            x.Entity.AdmissionNumber = $"BM-2025-{serial++}";
        long admissionNext = 1003;
        foreach (var x in created.Where(x => !x.LastYear).OrderBy(x => x.Admitted))
        {
            x.Entity.AdmissionNumber = $"BM-2026-{admissionNext++}";
            if (x.Admitted >= new DateOnly(2026, 5, 4))
                Audit(t, t.AdminUserId, "STUDENT_CREATED", nameof(Student), x.Entity.Id, new { x.Entity.FullName, x.Entity.AdmissionNumber }, x.Entity.CreatedAtUtc);
        }

        await FlushAsync(ct);
        return admissionNext;
    }

    private void SeedCoachingLeaves(TenantCtx t, Stu riya, Dictionary<string, Sec> batchByLabel)
    {
        var pastDays = t.WorkingDays.Where(d => d >= new DateOnly(2026, 7, 1) && d < today.AddDays(-2)).ToList();
        string[] otherReasons = ["School unit test on the same day", "Family function in Pune", "School practical exam", "Cousin's wedding in Surat"];
        var refused = false;
        foreach (var st in Shuffled(t.Students.Where(s => s != riya)).Take(8))
        {
            var from = Pick(pastDays);
            var to = Chance(0.6) ? from : ShiftToWorkingDay(t, from.AddDays(1));
            if (to >= today) continue;
            var sick = Chance(0.55);
            var reason = sick ? Pick(SickReasons) : Pick(otherReasons);
            var requested = sick ? At(from, 6, Between(0, 50)) : AtRandom(from.AddDays(-Between(2, 5)), 18, 22);
            // Medical leave and school exams are always approved; one family trip is turned down.
            if (!sick && IsOptionalTrip(reason) && !refused)
            {
                refused = true;
                AddLeave(t, st, from, to, reason, LeaveRequestStatus.Rejected, requested,
                    "Not approved: please don't miss the revision classes. Meet me if you want to talk about it.");
            }
            else
            {
                AddLeave(t, st, from, to, reason, LeaveRequestStatus.Approved, requested,
                    sick ? "Get well soon. Collect the DPP sheets from the office when you are back." : "Approved.");
            }
        }

        var day2 = ShiftToWorkingDay(t, today.AddDays(2));
        AddLeave(t, Pick(batchByLabel["11 JEE"].Students.Where(s => s != riya).ToList()), day2, day2, "School practical exam", LeaveRequestStatus.Pending, nowUtc.AddHours(-6));
        var day3 = ShiftToWorkingDay(t, today.AddDays(3));
        AddLeave(t, Pick(batchByLabel["12 NEET"].Students), day3, ShiftToWorkingDay(t, day3.AddDays(1)), "Going to Pune for a family wedding",
            LeaveRequestStatus.Pending, nowUtc.AddHours(-18), fromParent: true);
    }

    private async Task SeedCoachingExamsAsync(TenantCtx t, Dictionary<string, Sec> batchByLabel, Dictionary<string, Tch> facultyByName, Stu riya, CancellationToken ct)
    {
        var nandini = facultyByName["Nandini Rao"];
        var rakesh = facultyByName["Rakesh Gupta"];
        var shalini = facultyByName["Dr. Shalini Verma"];
        var sameer = facultyByName["Sameer Khan"];
        var pooja = facultyByName["Dr. Pooja Menon"];
        Tch Author(DemoContent.Q q) => q.Subject switch
        {
            "PHY" => q.Grade == 12 ? rakesh : nandini,
            "CHEM" => shalini,
            "MATH" => sameer,
            _ => pooja
        };
        var bank = AddQuestionBank(t, DemoContent.CoachingQuestions, Author, At(new DateOnly(2026, 6, 20), 15));
        const string rules = "+4 for a correct answer, −1 for a wrong one, 0 if you leave it blank. The timer keeps running if you leave the app.";

        void Attempts(ExamBuild build, Sec sec, Tch teacher, double share, Stu? skip = null)
        {
            foreach (var st in sec.Students)
            {
                if (st == skip || !Chance(share)) continue;
                var (start, ok) = AttemptStart(build.Exam);
                if (ok) AddAttempt(t, build, st, start, true, teacher.UserId);
            }
        }

        // Finished practice tests (this institute publishes tests without admin approval).
        var kinematics = AddExam(t, batchByLabel["11 JEE"], "PHY", nandini, "Practice Test", "Kinematics and laws of motion practice test", rules,
            At(new(2026, 11, 20), 16), At(new(2026, 11, 22), 22), 25, Questions(bank, "PHY", 11), 4m, 1m, ExamStatus.Closed,
            At(new(2026, 11, 18), 20), null, null);
        Attempts(kinematics, batchByLabel["11 JEE"], nandini, 0.93);

        var mole = AddExam(t, batchByLabel["11 NEET"], "CHEM", shalini, "Practice Test", "Mole concept and chemical bonding quiz", rules,
            At(new(2026, 12, 4), 16), At(new(2026, 12, 6), 22), 25, Questions(bank, "CHEM", 11), 4m, 1m, ExamStatus.Closed,
            At(new(2026, 12, 2), 21), null, null);
        Attempts(mole, batchByLabel["11 NEET"], shalini, 0.92);

        var cells = AddExam(t, batchByLabel["11 NEET"], "BIO", pooja, "Practice Test", "Cell biology quiz", rules,
            At(new(2026, 12, 11), 16), At(new(2026, 12, 13), 22), 15, Questions(bank, "BIO", 11), 4m, 1m, ExamStatus.Published,
            At(new(2026, 12, 9), 13), null, null);
        Attempts(cells, batchByLabel["11 NEET"], pooja, 0.9);

        var calculus = AddExam(t, batchByLabel["12 JEE"], "MATH", sameer, "Practice Test", "Matrices and calculus quiz", rules,
            At(new(2026, 12, 10), 11), At(new(2026, 12, 12), 22), 15, Questions(bank, "MATH", 12), 4m, 1m, ExamStatus.Published,
            At(new(2026, 12, 8), 13), null, null);
        Attempts(calculus, batchByLabel["12 JEE"], sameer, 0.9);

        var electrostatics = AddExam(t, batchByLabel["12 JEE"], "PHY", rakesh, "Practice Test", "Electrostatics practice test", rules,
            At(new(2026, 12, 18), 11), At(new(2026, 12, 20), 22), 20, Questions(bank, "PHY", 12), 4m, 1m, ExamStatus.Closed,
            At(new(2026, 12, 16), 12), null, null);
        Attempts(electrostatics, batchByLabel["12 JEE"], rakesh, 0.92);

        // Open right now for 11 JEE (Riya hasn't taken it yet).
        var live = AddExam(t, batchByLabel["11 JEE"], "MATH", sameer, "Practice Test", "Maths practice test: mixed topics",
            "6 questions: +4 for a correct answer, −1 for a wrong one. You get 20 minutes once you start. Open until Wednesday 10 pm.",
            At(today, 7), At(today.AddDays(2), 22), 20, Questions(bank, "MATH", 11), 4m, 1m, ExamStatus.Published,
            At(today.AddDays(-2), 21), null, null);
        Attempts(live, batchByLabel["11 JEE"], sameer, 0.45, skip: riya);

        // Coming up.
        var saturday = NextDay(today, DayOfWeek.Saturday);
        AddExam(t, batchByLabel["12 NEET"], "CHEM", shalini, "Practice Test", "Solutions and chemical kinetics quiz", rules,
            At(saturday, 12), At(saturday.AddDays(1), 22), 15, Questions(bank, "CHEM", 12), 4m, 1m, ExamStatus.Published,
            nowUtc.AddHours(-20), null, null);
        var monday = NextDay(today, DayOfWeek.Monday);
        AddExam(t, batchByLabel["12 NEET"], "BIO", pooja, "Practice Test", "Genetics quiz", rules,
            At(monday, 12), At(monday.AddDays(1), 22), 15, Questions(bank, "BIO", 12), 4m, 1m, ExamStatus.Published,
            nowUtc.AddHours(-4), null, null);

        await FlushAsync(ct);
    }

    private async Task SeedCoachingNoticesAsync(TenantCtx t, Dictionary<string, Sec> batchByLabel, Dictionary<int, ClassRoom> classes, Stu riya, CancellationToken ct)
    {
        var students = t.Students.Select(s => s.UserId).ToList();
        var parents = t.ParentUsers.Select(p => p.UserId).Distinct().ToList();
        var teachers = t.Teachers.Select(x => x.UserId).ToList();
        var everyone = students.Concat(parents).Concat(teachers).Distinct().ToList();
        var studentsAndParents = students.Concat(parents).Distinct().ToList();
        List<Guid> OfClass(int order) => t.Students.Where(s => s.Section.Grade == order).SelectMany(s => s.Parents.Select(p => p.UserId).Append(s.UserId)).Distinct().ToList();
        List<Guid> OfBatch(string label) => batchByLabel[label].Students.SelectMany(s => s.Parents.Select(p => p.UserId).Append(s.UserId)).Distinct().ToList();
        var demo = new List<Guid> { riya.UserId, t.Teachers[0].UserId, t.AdminUserId };
        demo.AddRange(riya.Parents.Select(p => p.UserId));

        var all = new[] { (NoticeTargetType.All, (string?)null) };
        var toStudentsAndParents = new[] { (NoticeTargetType.Role, (string?)RoleCodes.Student), (NoticeTargetType.Role, (string?)RoleCodes.Parent) };
        var admin = t.AdminUserId;

        var welcome = await db.Notices.FirstOrDefaultAsync(n => n.Title.StartsWith("Welcome"), ct);
        if (welcome is not null)
        {
            welcome.PublishedAtUtc = At(new DateOnly(2026, 5, 28), 11);
            welcome.CreatedAtUtc = welcome.PublishedAtUtc;
            welcome.IsPinned = false;
            welcome.Body = "Batches begin on Monday, 1 June. Morning batches start at 7:00 am, evening batches at 4:00 pm.";
            foreach (var uid in everyone.Where(_ => Chance(0.9)))
                Add(new NoticeRead { NoticeId = welcome.Id, UserId = uid, ReadAtUtc = welcome.PublishedAtUtc.AddMinutes(rng.Next(30, 60 * 72)) });
        }

        AddNotice(t, admin, "Diwali break",
            "No classes from Friday 6 November to Wednesday 11 November. Classes resume on Thursday 12 November. Use the break to finish your pending DPPs.",
            At(new DateOnly(2026, 10, 30), 12), false, all, everyone, demo);
        AddNotice(t, admin, "Sunday online doubt sessions for Grade 12",
            "From Sunday 29 November, Grade 12 batches will have online doubt sessions at 11 am. Join them in ClassDesk when the session starts.",
            At(new DateOnly(2026, 11, 25), 15), false, new[] { (NoticeTargetType.Class, (string?)classes[12].Id.ToString()) }, OfClass(12), demo);
        AddNotice(t, admin, "Grand Test 3 results",
            "Grand Test 3 marks are now in ClassDesk under Marks. Students who scored below 40% in any subject should meet their faculty this week.",
            At(new DateOnly(2026, 12, 15), 18), false, toStudentsAndParents, studentsAndParents, demo);
        AddNotice(t, admin, "Term 3 fees are due",
            "Term 3 fees were due on 15 December. If you have not paid yet, please pay this week — online in ClassDesk, by UPI or by bank transfer.",
            At(new DateOnly(2026, 12, 17), 11), false, new[] { (NoticeTargetType.Role, (string?)RoleCodes.Parent) }, parents, demo);
        AddNotice(t, admin, "Institute closed on Christmas Day",
            "The institute is closed on Friday 25 December. Classes run as usual on Saturday 26 December.",
            At(new DateOnly(2026, 12, 21), 10), false, all, everyone, demo);
        AddNotice(t, admin, "Faculty meeting on Tuesday 29 December",
            "Faculty meeting at 1 pm in Room 1. Agenda: the Grand Test 4 paper, the January revision plan for Grade 12, and parent–teacher meeting slots.",
            At(new DateOnly(2026, 12, 24), 13), false, new[] { (NoticeTargetType.Role, (string?)RoleCodes.Teacher) }, teachers, demo);
        AddNotice(t, admin, "Grand Test 4 on Sunday 10 January",
            "Grand Test 4 for all batches on Sunday 10 January, 9 am to 12 noon. Syllabus: everything taught up to 31 December. Please report by 8:40 am.",
            At(new DateOnly(2026, 12, 26), 17), true, all, everyone, demo);
        AddNotice(t, admin, "Parent–teacher meetings on 9 and 10 January",
            "Faculty will meet parents on Saturday 9 January from 4 pm to 7 pm, and on Sunday 10 January after Grand Test 4. If you can't come, ask for a video meeting in ClassDesk.",
            At(new DateOnly(2026, 12, 27), 12), false, new[] { (NoticeTargetType.Role, (string?)RoleCodes.Parent) }, parents, demo);
        AddNotice(t, t.Teachers[0].UserId, "11 JEE: extra online class tonight at 8 pm",
            "Extra online class tonight at 8 pm: Laws of motion — problem solving. Keep this week's DPP with you. Join it in ClassDesk.",
            NotAfterNow(At(today, 10, 30), 20), false, new[] { (NoticeTargetType.Section, (string?)batchByLabel["11 JEE"].Id.ToString()) }, OfBatch("11 JEE"), demo);
    }

    private void SeedCoachingCalendar(TenantCtx t)
    {
        var planned = At(new DateOnly(2026, 5, 6), 11);
        foreach (var (from, to, name) in CoachingHolidays)
            AddEvent(t, name, name == "Diwali break" ? "Classes resume on Thursday 12 November." : null, CalendarEventType.Holiday, from, to, planned);
        AddEvent(t, "Batches begin", "Morning batches at 7 am, evening batches at 4 pm.", CalendarEventType.Event, new(2026, 6, 1), new(2026, 6, 1), planned);
        AddEvent(t, "Grand Test 1", "9 am to 12 noon, all batches.", CalendarEventType.Exam, new(2026, 8, 16), new(2026, 8, 16), planned);
        AddEvent(t, "Grand Test 2", "9 am to 12 noon, all batches.", CalendarEventType.Exam, new(2026, 10, 11), new(2026, 10, 11), planned);
        AddEvent(t, "Grand Test 3", "9 am to 12 noon, all batches.", CalendarEventType.Exam, new(2026, 12, 13), new(2026, 12, 13), planned);
        AddEvent(t, "Grand Test 4", "9 am to 12 noon, all batches.", CalendarEventType.Exam, new(2027, 1, 10), new(2027, 1, 10), planned);
        AddEvent(t, "Parent–teacher meetings", "Saturday 4 pm to 7 pm, and Sunday after Grand Test 4.", CalendarEventType.Event, new(2027, 1, 9), new(2027, 1, 10), At(new DateOnly(2026, 12, 27), 12));
        AddEvent(t, "Board exam strategy seminar (Grade 12)", "10 am in Room 1.", CalendarEventType.Event, new(2027, 1, 17), new(2027, 1, 17), At(new DateOnly(2026, 12, 20), 12));
        Audit(t, t.AdminUserId, "CALENDAR_EVENT_CREATED", nameof(CalendarEvent), t.YearId, new { Title = "Parent–teacher meetings", StartDate = new DateOnly(2027, 1, 9) }, At(new DateOnly(2026, 12, 27), 12));
    }

    private void SeedCoachingLive(TenantCtx t, Dictionary<string, Sec> batchByLabel, Dictionary<string, Tch> facultyByName, Stu riya)
    {
        var nandini = facultyByName["Nandini Rao"];
        var rakesh = facultyByName["Rakesh Gupta"];
        var shalini = facultyByName["Dr. Shalini Verma"];
        var sameer = facultyByName["Sameer Khan"];
        var pooja = facultyByName["Dr. Pooja Menon"];
        const string doubts = "Bring your doubts from the DPPs and the last mock test.";

        // Sunday online doubt sessions for Grade 12 since 29 November (none on Grand Test day).
        var sessions = new (DateOnly Day, Tch JeeTeacher, string JeeSubject, string JeeTitle, Tch NeetTeacher, string NeetSubject, string NeetTitle)[]
        {
            (new(2026, 11, 29), sameer, "MATH", "Sunday doubt session: Continuity and differentiability", shalini, "CHEM", "Sunday doubt session: Solutions"),
            (new(2026, 12, 6), rakesh, "PHY", "Sunday doubt session: Current electricity", pooja, "BIO", "NEET biology revision: Human reproduction"),
            (new(2026, 12, 20), rakesh, "PHY", "Sunday doubt session: Electrostatics", shalini, "CHEM", "Sunday doubt session: Electrochemistry"),
            (new(2026, 12, 27), sameer, "MATH", "Sunday doubt session: Applications of derivatives", pooja, "BIO", "NEET biology revision: Human physiology"),
        };
        foreach (var s in sessions.Where(x => x.Day < today))
        {
            var booked = At(s.Day.AddDays(-3), 20, Between(0, 40));
            AddEndedOnlineClass(t, batchByLabel["12 JEE"], s.JeeSubject, s.JeeTeacher, s.JeeTitle, doubts, At(s.Day, 11), 90, booked);
            AddEndedOnlineClass(t, batchByLabel["12 NEET"], s.NeetSubject, s.NeetTeacher, s.NeetTitle, doubts, At(s.Day, 11), 90, booked);
        }

        // Tonight, and next Sunday.
        AddScheduledOnlineClass(t, batchByLabel["11 JEE"], "PHY", nandini, "Extra class: Laws of motion — problem solving",
            "We will solve the hardest questions from this week's DPP together.", StillAhead(today, 20), 75, At(today, 10, 25));
        var sunday = NextDay(today, DayOfWeek.Sunday);
        var bookedSunday = nowUtc.AddHours(-28);
        AddScheduledOnlineClass(t, batchByLabel["11 JEE"], "PHY", nandini, "Doubt session: Thermodynamics", doubts, At(sunday, 11), 90, bookedSunday);
        AddScheduledOnlineClass(t, batchByLabel["12 JEE"], "PHY", rakesh, "Sunday doubt session: Electromagnetic induction", doubts, At(sunday, 11), 90, bookedSunday);
        AddScheduledOnlineClass(t, batchByLabel["12 NEET"], "CHEM", shalini, "Sunday doubt session: Chemical kinetics", doubts, At(sunday, 11), 90, bookedSunday);

        // Parent–teacher meetings.
        AddMeeting(t, riya, t.AdminUserId, t.AdminName, null, "First term progress", "Riya's first months at the institute, attendance and test results.",
            At(new DateOnly(2026, 11, 28), 11), 20, At(new DateOnly(2026, 11, 25), 16), LiveSessionStatus.Ended);
        var twelveJee = batchByLabel["12 JEE"].Students.OrderBy(s => s.Ability).First();
        AddMeeting(t, twelveJee, rakesh.UserId, rakesh.Name, rakesh, "JEE Main preparation", "Mock test scores in Physics and a plan for January.",
            At(new DateOnly(2026, 12, 12), 12, 30), 20, At(new DateOnly(2026, 12, 9), 13), LiveSessionStatus.Ended);
        AddMeeting(t, riya, nandini.UserId, nandini.Name, nandini, "Mock test performance review", "Riya's weekly mock scores and a plan for Physics.",
            At(NextDay(today, DayOfWeek.Saturday), 19, 30), 20, nowUtc.AddHours(-26), LiveSessionStatus.Scheduled);
        var neet = batchByLabel["11 NEET"].Students.OrderBy(s => s.SkillIn("BIO")).First();
        AddMeeting(t, neet, pooja.UserId, pooja.Name, pooja, "Biology scores and study plan", "Recent Biology test scores and a weekly NCERT reading plan.",
            At(new DateOnly(2027, 1, 9), 16, 30), 15, nowUtc.AddHours(-9), LiveSessionStatus.Scheduled);
        AddMeeting(t, Pick(batchByLabel["10 Foundation"].Students), sameer.UserId, sameer.Name, sameer, "Maths progress", "Foundation maths scores and homework.",
            At(new DateOnly(2026, 12, 19), 12), 15, At(new DateOnly(2026, 12, 15), 13), LiveSessionStatus.Cancelled,
            "The parent could not make it and will come to the meeting on 9 January.");
    }

    private void SeedCoachingDiscounts(TenantCtx t, Stu riya)
    {
        var may = At(new DateOnly(2026, 5, 20), 12);
        var tops = t.Students.Where(s => s != riya).OrderByDescending(s => s.Ability).Take(3).ToList();
        var percents = new[] { 30m, 25m, 20m };
        for (var i = 0; i < tops.Count; i++)
        {
            var st = tops[i];
            var reason = st.Section.Grade == 12
                ? "Scholarship renewed: top 3 in last year's Grand Tests"
                : i == 0 ? "Scholarship: 96% in the Class 10 board exam" : "Scholarship: top 10 in the Bright Minds entrance test";
            AddDiscount(t, st, DiscountKind.Scholarship, DiscountValueType.Percent, percents[i], 0, reason, ApprovalStatus.Approved, may.AddDays(i));
        }

        foreach (var g in t.Students.GroupBy(s => s.Parents[0].UserId).Where(g => g.Count() > 1))
        {
            var ordered = g.OrderByDescending(s => s.Section.Grade).ToList();
            var older = ordered[0];
            AddDiscount(t, ordered[^1], DiscountKind.Sibling, DiscountValueType.Percent, 10m, 0,
                $"Sibling discount: {older.Name.Split(' ')[0]} is in {older.Section.ClassName}", ApprovalStatus.Approved, may.AddDays(3));
        }

        var candidate = t.Students.Where(s => s != riya && !t.AppliedDiscounts.Any(d => d.StudentId == s.Id) && s.Section.Grade == 11)
            .OrderByDescending(s => s.Ability).First();
        AddDiscount(t, candidate, DiscountKind.Scholarship, DiscountValueType.Percent, 20m, 0,
            "Request for a 20% scholarship: cleared the NTSE stage 1 exam", ApprovalStatus.Pending, NotAfterNow(At(today.AddDays(-3), 12)));
    }
}
