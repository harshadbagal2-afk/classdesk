using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.Finance;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Entities.Learning;
using ClassDesk.Domain.Entities.Operations;
using ClassDesk.Domain.Entities.Platform;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClassDesk.Infrastructure.Persistence.Seeding;

public sealed class DatabaseSeeder(
    AppDbContext db,
    ICurrentTenant currentTenant,
    IPasswordHasher passwordHasher,
    IDateTimeProvider clock,
    ILogger<DatabaseSeeder> logger)
{
    public const string DemoPassword = "Password@123";

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await db.Roles.IgnoreQueryFilters().AnyAsync(ct) && await db.Tenants.IgnoreQueryFilters().AnyAsync(ct))
        {
            logger.LogInformation("ClassDesk database already seeded; skipping demo seed.");
            return;
        }

        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(now);
        var demoHash = passwordHasher.Hash(DemoPassword);

        // 1. Platform Roles
        var roles = new Dictionary<string, Role>
        {
            [RoleCodes.SuperAdmin] = new() { Code = RoleCodes.SuperAdmin, Name = "Super Admin", Description = "Platform owner managing all schools and coaching institutes" },
            [RoleCodes.Admin] = new() { Code = RoleCodes.Admin, Name = "Admin", Description = "Full administration access within a single school or institute" },
            [RoleCodes.Accountant] = new() { Code = RoleCodes.Accountant, Name = "Accountant", Description = "Fees, payments, receipts and fee reports" },
            [RoleCodes.Teacher] = new() { Code = RoleCodes.Teacher, Name = "Teacher", Description = "Assigned classes, attendance, homework, exams, marks" },
            [RoleCodes.Student] = new() { Code = RoleCodes.Student, Name = "Student", Description = "Personal timetable, attendance, homework, exams, fees" },
            [RoleCodes.Parent] = new() { Code = RoleCodes.Parent, Name = "Parent", Description = "Linked children attendance, marks, and fees" }
        };
        db.Roles.AddRange(roles.Values);

        // 2. Platform Tenants (2 isolated institutes)
        var classDeskTenant = new Tenant
        {
            Code = "CLASSDESK",
            Name = "ClassDesk Public School",
            InstituteType = InstituteType.School,
            City = "Pune",
            State = "Maharashtra",
            Address = "42 FC Road, Shivajinagar, Pune 411005",
            ContactEmail = "admin@classdesk.school",
            ContactPhone = "+919800000001",
            PlanName = "Pro",
            MaxStudents = 500,
            IsActive = true,
            Notes = "Primary demo K-12 school with full sample data"
        };

        var brightMindsTenant = new Tenant
        {
            Code = "BRIGHT",
            Name = "Bright Minds Coaching",
            InstituteType = InstituteType.Coaching,
            City = "Mumbai",
            State = "Maharashtra",
            Address = "18 Linking Road, Bandra West, Mumbai 400050",
            ContactEmail = "admin@brightminds.school",
            ContactPhone = "+919850000001",
            PlanName = "Standard",
            MaxStudents = 200,
            IsActive = true,
            Notes = "Secondary demo coaching institute for strict multi-tenant isolation"
        };
        db.Tenants.AddRange(classDeskTenant, brightMindsTenant);

        // 3. Dedicated Platform Super Admin (TenantId = null, SUPER_ADMIN only)
        using (currentTenant.BeginScope(null, bypass: true))
        {
            var superAdminUser = new User
            {
                TenantId = null,
                FullName = "Platform Owner",
                Email = "superadmin@classdesk.school",
                Phone = "+919899999999",
                PasswordHash = demoHash,
                MustChangePassword = false,
                IsActive = true,
                PreferredLanguage = "en"
            };
            superAdminUser.UserRoles.Add(new UserRole { UserId = superAdminUser.Id, RoleId = roles[RoleCodes.SuperAdmin].Id, AssignedAtUtc = now });
            db.Users.Add(superAdminUser);
            await db.SaveChangesAsync(ct);
        }

        // 4. Seed Tenant 1: ClassDesk Public School
        using (currentTenant.BeginScope(classDeskTenant.Id, bypass: false))
        {
            SeedClassDeskSchool(roles, demoHash, now, today, classDeskTenant.Id);
            await db.SaveChangesAsync(ct);
        }

        // 5. Seed Tenant 2: Bright Minds Coaching
        using (currentTenant.BeginScope(brightMindsTenant.Id, bypass: false))
        {
            SeedBrightMindsCoaching(roles, demoHash, now, today, brightMindsTenant.Id);
            await db.SaveChangesAsync(ct);
        }

        logger.LogInformation("ClassDesk multi-tenant demo seed completed successfully (2 institutes + platform SUPER_ADMIN).");
    }

    private void SeedClassDeskSchool(
        Dictionary<string, Role> roles,
        string demoHash,
        DateTime now,
        DateOnly today,
        Guid tenantId)
    {
        var invSequence = new NumberSequence { TenantId = tenantId, Key = "INVOICE", Prefix = "INV-2026-", NextValue = 1001 };
        var rcpSequence = new NumberSequence { TenantId = tenantId, Key = "RECEIPT", Prefix = "RCP-2026-", NextValue = 1001 };
        db.NumberSequences.AddRange(
            invSequence,
            rcpSequence,
            new NumberSequence { TenantId = tenantId, Key = "ADMISSION", Prefix = "ADM-2026-", NextValue = 1031 });

        db.Settings.AddRange(
            new Setting { TenantId = tenantId, Key = "school.profile", Category = "SCHOOL", Description = "School branding details", ValueJson = """{"name":"ClassDesk Public School","city":"Pune","state":"Maharashtra","country":"India","currency":"INR","supportedLanguages":["en","hi","mr"]}""" },
            new Setting { TenantId = tenantId, Key = "attendance.mode", Category = "ATTENDANCE", Description = "DAILY | PERIOD_WISE | BOTH", ValueJson = "\"BOTH\"" },
            new Setting { TenantId = tenantId, Key = "attendance.lowThresholdPercent", Category = "ATTENDANCE", Description = "Flag students below this percentage", ValueJson = "75" },
            new Setting { TenantId = tenantId, Key = "attendance.teacherEditWindowHours", Category = "ATTENDANCE", Description = "Hours teacher can edit submitted attendance", ValueJson = "24" },
            new Setting { TenantId = tenantId, Key = "fees.partialPaymentEnabled", Category = "FEES", Description = "Allow partial invoice payments", ValueJson = "true" },
            new Setting { TenantId = tenantId, Key = "fees.lateFinePerDayMinor", Category = "FEES", Description = "Late fine per day in paise", ValueJson = "5000" },
            new Setting { TenantId = tenantId, Key = "fees.makerCheckerDiscountThresholdMinor", Category = "FEES", Description = "Concessions above ₹5,000 require admin approval", ValueJson = "500000" },
            new Setting { TenantId = tenantId, Key = "exam.requireAdminApproval", Category = "EXAM", Description = "Require admin approval before publishing exams", ValueJson = "true" });

        User CreateUser(string fullName, string email, string phone, params string[] roleCodes)
        {
            var u = new User
            {
                TenantId = tenantId,
                FullName = fullName,
                Email = email.ToLowerInvariant(),
                Phone = phone,
                PasswordHash = demoHash,
                MustChangePassword = false,
                IsActive = true,
                PreferredLanguage = "en"
            };
            foreach (var code in roleCodes)
                u.UserRoles.Add(new UserRole { UserId = u.Id, RoleId = roles[code].Id, AssignedAtUtc = now });
            db.Users.Add(u);
            return u;
        }

        // School ADMIN only (NOT SUPER_ADMIN — platform owner has a separate login!)
        var adminUser = CreateUser("Aarav Kulkarni", "admin@classdesk.school", "+919800000001", RoleCodes.Admin);
        var accountantUser = CreateUser("Meera Deshmukh", "accountant@classdesk.school", "+919800000002", RoleCodes.Accountant);

        var teacherSpecs = new[]
        {
            ("Priya Sharma", "teacher1@classdesk.school", "+919800000101", "EMP-001", "M.Sc. Mathematics, B.Ed."),
            ("Rohan Patil", "teacher2@classdesk.school", "+919800000102", "EMP-002", "M.Sc. Physics, B.Ed."),
            ("Sneha Joshi", "teacher3@classdesk.school", "+919800000103", "EMP-003", "M.A. English, B.Ed.")
        };

        var teachers = new List<Teacher>();
        foreach (var (name, email, phone, empCode, qual) in teacherSpecs)
        {
            var tu = CreateUser(name, email, phone, RoleCodes.Teacher);
            var t = new Teacher
            {
                TenantId = tenantId,
                UserId = tu.Id,
                EmployeeCode = empCode,
                FullName = name,
                Qualification = qual,
                JoinedOn = new DateOnly(2023, 6, 15),
                IsActive = true
            };
            teachers.Add(t);
            db.Teachers.Add(t);
        }

        var year = new AcademicYear
        {
            TenantId = tenantId,
            Name = "2026-27",
            StartDate = new DateOnly(2026, 4, 1),
            EndDate = new DateOnly(2027, 3, 31),
            IsActive = true
        };
        db.AcademicYears.Add(year);

        var grade9 = new ClassRoom { TenantId = tenantId, Name = "Grade 9", SortOrder = 9 };
        var grade10 = new ClassRoom { TenantId = tenantId, Name = "Grade 10", SortOrder = 10 };
        db.ClassRooms.AddRange(grade9, grade10);

        var sec9A = new Section { TenantId = tenantId, ClassRoomId = grade9.Id, Name = "A", Capacity = 35, ClassTeacherId = teachers[0].Id };
        var sec10A = new Section { TenantId = tenantId, ClassRoomId = grade10.Id, Name = "A", Capacity = 35, ClassTeacherId = teachers[1].Id };
        db.Sections.AddRange(sec9A, sec10A);

        var subjects = new[]
        {
            new Subject { TenantId = tenantId, Code = "MATH", Name = "Mathematics" },
            new Subject { TenantId = tenantId, Code = "SCI", Name = "Science" },
            new Subject { TenantId = tenantId, Code = "ENG", Name = "English" },
            new Subject { TenantId = tenantId, Code = "HIST", Name = "History" },
            new Subject { TenantId = tenantId, Code = "COMP", Name = "Computer Science" },
            new Subject { TenantId = tenantId, Code = "HINDI", Name = "Hindi" }
        };
        db.Subjects.AddRange(subjects);

        var classSubjects = new List<ClassSubject>();
        foreach (var cls in new[] { grade9, grade10 })
        {
            foreach (var sub in subjects)
            {
                var cs = new ClassSubject
                {
                    AcademicYearId = year.Id,
                    ClassRoomId = cls.Id,
                    SubjectId = sub.Id,
                    DefaultMaxMarks = 100m,
                    DefaultPassMarks = 35m
                };
                classSubjects.Add(cs);
                db.ClassSubjects.Add(cs);
            }
        }

        void Assign(Teacher t, Section s, ClassRoom cls, string subjectCode)
        {
            var sub = subjects.First(x => x.Code == subjectCode);
            var cs = classSubjects.First(x => x.ClassRoomId == cls.Id && x.SubjectId == sub.Id);
            db.TeacherSubjectAssignments.Add(new TeacherSubjectAssignment
            {
                AcademicYearId = year.Id,
                TeacherId = t.Id,
                SectionId = s.Id,
                ClassSubjectId = cs.Id
            });
        }

        Assign(teachers[0], sec9A, grade9, "MATH");
        Assign(teachers[0], sec10A, grade10, "MATH");
        Assign(teachers[0], sec9A, grade9, "COMP");
        Assign(teachers[1], sec9A, grade9, "SCI");
        Assign(teachers[1], sec10A, grade10, "SCI");
        Assign(teachers[1], sec10A, grade10, "COMP");
        Assign(teachers[2], sec9A, grade9, "ENG");
        Assign(teachers[2], sec10A, grade10, "ENG");
        Assign(teachers[2], sec9A, grade9, "HIST");
        Assign(teachers[2], sec10A, grade10, "HIST");
        Assign(teachers[2], sec9A, grade9, "HINDI");
        Assign(teachers[2], sec10A, grade10, "HINDI");

        var firstNames = new[]
        {
            "Aarav", "Ananya", "Vihaan", "Diya", "Kabir", "Isha", "Reyansh", "Myra", "Arjun", "Saanvi",
            "Aditya", "Aadhya", "Vivaan", "Pari", "Rohan", "Kavya", "Siddharth", "Tanvi", "Karan", "Neha",
            "Om", "Riya", "Pranav", "Shruti", "Nikhil", "Pooja", "Harsh", "Sakshi", "Yash", "Aditi"
        };
        var lastNames = new[]
        {
            "Desai", "Kulkarni", "Patil", "Joshi", "Sharma", "Verma", "Nair", "Iyer", "More", "Jadhav"
        };

        var students = new List<Student>();
        for (var i = 0; i < 30; i++)
        {
            var idx = i + 1;
            var fullName = $"{firstNames[i]} {lastNames[i % lastNames.Length]}";
            var su = CreateUser(fullName, $"student{idx}@classdesk.school", $"+91981000{idx:D4}", RoleCodes.Student);
            var isGrade9 = i < 15;
            var student = new Student
            {
                TenantId = tenantId,
                UserId = su.Id,
                AdmissionNumber = $"ADM-2026-{1000 + idx}",
                FullName = fullName,
                Gender = i % 2 == 0 ? Gender.Male : Gender.Female,
                DateOfBirth = new DateOnly(isGrade9 ? 2012 : 2011, (i % 12) + 1, (i % 27) + 1),
                Address = $"{12 + i}, Shivajinagar, Pune 411005",
                EmergencyContact = $"+91982000{idx:D4}",
                AdmittedOn = new DateOnly(2026, 4, 2),
                IsActive = true
            };
            students.Add(student);
            db.Students.Add(student);

            db.StudentEnrollments.Add(new StudentEnrollment
            {
                StudentId = student.Id,
                AcademicYearId = year.Id,
                ClassRoomId = isGrade9 ? grade9.Id : grade10.Id,
                SectionId = isGrade9 ? sec9A.Id : sec10A.Id,
                RollNumber = $"{(isGrade9 ? idx : idx - 15):D2}",
                Status = EnrollmentStatus.Active
            });
        }

        var parent1User = CreateUser("Rajesh Desai", "parent1@classdesk.school", "+919830000001", RoleCodes.Parent);
        var parent1 = new Parent { TenantId = tenantId, UserId = parent1User.Id, FullName = "Rajesh Desai", Occupation = "Engineer", Relation = "Father" };
        db.Parents.Add(parent1);
        db.ParentStudents.Add(new ParentStudent { ParentId = parent1.Id, StudentId = students[0].Id, IsPrimaryContact = true });
        db.ParentStudents.Add(new ParentStudent { ParentId = parent1.Id, StudentId = students[15].Id, IsPrimaryContact = true });

        var parent2User = CreateUser("Sunita Kulkarni", "parent2@classdesk.school", "+919830000002", RoleCodes.Parent);
        var parent2 = new Parent { TenantId = tenantId, UserId = parent2User.Id, FullName = "Sunita Kulkarni", Occupation = "Doctor", Relation = "Mother" };
        db.Parents.Add(parent2);
        db.ParentStudents.Add(new ParentStudent { ParentId = parent2.Id, StudentId = students[1].Id, IsPrimaryContact = true });

        var days = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        var slotTimes = new[]
        {
            (1, new TimeOnly(8, 30), new TimeOnly(9, 15)),
            (2, new TimeOnly(9, 20), new TimeOnly(10, 5)),
            (3, new TimeOnly(10, 20), new TimeOnly(11, 5))
        };
        foreach (var day in days)
        {
            db.TimetableSlots.Add(new TimetableSlot { TenantId = tenantId, AcademicYearId = year.Id, SectionId = sec9A.Id, SubjectId = subjects[0].Id, TeacherId = teachers[0].Id, DayOfWeek = day, PeriodNumber = slotTimes[0].Item1, StartTime = slotTimes[0].Item2, EndTime = slotTimes[0].Item3, Room = "101" });
            db.TimetableSlots.Add(new TimetableSlot { TenantId = tenantId, AcademicYearId = year.Id, SectionId = sec9A.Id, SubjectId = subjects[1].Id, TeacherId = teachers[1].Id, DayOfWeek = day, PeriodNumber = slotTimes[1].Item1, StartTime = slotTimes[1].Item2, EndTime = slotTimes[1].Item3, Room = "101" });
            db.TimetableSlots.Add(new TimetableSlot { TenantId = tenantId, AcademicYearId = year.Id, SectionId = sec9A.Id, SubjectId = subjects[2].Id, TeacherId = teachers[2].Id, DayOfWeek = day, PeriodNumber = slotTimes[2].Item1, StartTime = slotTimes[2].Item2, EndTime = slotTimes[2].Item3, Room = "101" });

            db.TimetableSlots.Add(new TimetableSlot { TenantId = tenantId, AcademicYearId = year.Id, SectionId = sec10A.Id, SubjectId = subjects[1].Id, TeacherId = teachers[1].Id, DayOfWeek = day, PeriodNumber = slotTimes[0].Item1, StartTime = slotTimes[0].Item2, EndTime = slotTimes[0].Item3, Room = "201" });
            db.TimetableSlots.Add(new TimetableSlot { TenantId = tenantId, AcademicYearId = year.Id, SectionId = sec10A.Id, SubjectId = subjects[2].Id, TeacherId = teachers[2].Id, DayOfWeek = day, PeriodNumber = slotTimes[1].Item1, StartTime = slotTimes[1].Item2, EndTime = slotTimes[1].Item3, Room = "201" });
            db.TimetableSlots.Add(new TimetableSlot { TenantId = tenantId, AcademicYearId = year.Id, SectionId = sec10A.Id, SubjectId = subjects[0].Id, TeacherId = teachers[0].Id, DayOfWeek = day, PeriodNumber = slotTimes[2].Item1, StartTime = slotTimes[2].Item2, EndTime = slotTimes[2].Item3, Room = "201" });
        }

        for (var d = 5; d >= 1; d--)
        {
            var date = today.AddDays(-d);
            var s9 = new AttendanceSession { TenantId = tenantId, AcademicYearId = year.Id, SectionId = sec9A.Id, MarkedByTeacherId = teachers[0].Id, Mode = AttendanceMode.Daily, AttendanceDate = date, LockedAtUtc = now.AddDays(-d).AddHours(10) };
            var s10 = new AttendanceSession { TenantId = tenantId, AcademicYearId = year.Id, SectionId = sec10A.Id, MarkedByTeacherId = teachers[1].Id, Mode = AttendanceMode.Daily, AttendanceDate = date, LockedAtUtc = now.AddDays(-d).AddHours(10) };
            db.AttendanceSessions.AddRange(s9, s10);

            for (var i = 0; i < 30; i++)
            {
                var status = (i is 2 or 17 && d <= 2) ? AttendanceStatus.Absent
                    : (i % 9 == 0 && d == 3) ? AttendanceStatus.Late
                    : AttendanceStatus.Present;
                db.AttendanceRecords.Add(new AttendanceRecord
                {
                    SessionId = i < 15 ? s9.Id : s10.Id,
                    StudentId = students[i].Id,
                    Status = status
                });
            }
        }

        var unitTest = new ExamType { TenantId = tenantId, AcademicYearId = year.Id, Name = "Unit Test", WeightagePercent = 20m, SortOrder = 1 };
        var midTerm = new ExamType { TenantId = tenantId, AcademicYearId = year.Id, Name = "Mid-Term", WeightagePercent = 30m, SortOrder = 2 };
        var finalExam = new ExamType { TenantId = tenantId, AcademicYearId = year.Id, Name = "Final", WeightagePercent = 40m, SortOrder = 3 };
        var practical = new ExamType { TenantId = tenantId, AcademicYearId = year.Id, Name = "Practical", WeightagePercent = 10m, SortOrder = 4 };
        db.ExamTypes.AddRange(unitTest, midTerm, finalExam, practical);

        var scale = new GradeScale { TenantId = tenantId, Name = "Default K-12 Scale", IsDefault = true };
        db.GradeScales.Add(scale);
        db.GradeBands.AddRange(
            new GradeBand { GradeScaleId = scale.Id, Code = "A+", MinPercent = 90m, MaxPercent = 100m, Remark = "Outstanding", IsPassing = true },
            new GradeBand { GradeScaleId = scale.Id, Code = "A", MinPercent = 80m, MaxPercent = 89.99m, Remark = "Excellent", IsPassing = true },
            new GradeBand { GradeScaleId = scale.Id, Code = "B", MinPercent = 70m, MaxPercent = 79.99m, Remark = "Very Good", IsPassing = true },
            new GradeBand { GradeScaleId = scale.Id, Code = "C", MinPercent = 55m, MaxPercent = 69.99m, Remark = "Good", IsPassing = true },
            new GradeBand { GradeScaleId = scale.Id, Code = "D", MinPercent = 35m, MaxPercent = 54.99m, Remark = "Pass", IsPassing = true },
            new GradeBand { GradeScaleId = scale.Id, Code = "F", MinPercent = 0m, MaxPercent = 34.99m, Remark = "Needs Support", IsPassing = false });

        var q1 = new Question { TenantId = tenantId, SubjectId = subjects[0].Id, CreatedByTeacherId = teachers[0].Id, Type = QuestionType.SingleChoice, Prompt = "What is the value of (a + b)²?", DefaultMarks = 2m, Difficulty = "Easy" };
        db.Questions.Add(q1);
        db.QuestionOptions.AddRange(
            new QuestionOption { QuestionId = q1.Id, Text = "a² + 2ab + b²", IsCorrect = true, SortOrder = 1 },
            new QuestionOption { QuestionId = q1.Id, Text = "a² - 2ab + b²", IsCorrect = false, SortOrder = 2 },
            new QuestionOption { QuestionId = q1.Id, Text = "a² + b²", IsCorrect = false, SortOrder = 3 });

        var sampleExam = new Exam
        {
            TenantId = tenantId,
            AcademicYearId = year.Id,
            ExamTypeId = unitTest.Id,
            SectionId = sec9A.Id,
            SubjectId = subjects[0].Id,
            CreatedByTeacherId = teachers[0].Id,
            Title = "Algebra Unit Test 1",
            Instructions = "Answer all questions within the server-controlled timer.",
            StartsAtUtc = now.AddDays(3),
            EndsAtUtc = now.AddDays(3).AddHours(2),
            DurationMinutes = 30,
            TotalMarks = 20m,
            PassingMarks = 7m,
            Status = ExamStatus.Published,
            ApprovedByUserId = adminUser.Id,
            ApprovedAtUtc = now
        };
        db.Exams.Add(sampleExam);
        db.ExamQuestions.Add(new ExamQuestion
        {
            ExamId = sampleExam.Id,
            SourceQuestionId = q1.Id,
            SortOrder = 1,
            Marks = 2m,
            TypeSnapshot = q1.Type,
            PromptSnapshot = q1.Prompt,
            OptionsSnapshotJson = """[{"text":"a² + 2ab + b²","isCorrect":true},{"text":"a² - 2ab + b²","isCorrect":false},{"text":"a² + b²","isCorrect":false}]"""
        });

        for (var i = 0; i < 15; i++)
        {
            var score = 55m + ((i * 7) % 42);
            var grade = score >= 90 ? "A+" : score >= 80 ? "A" : score >= 70 ? "B" : "C";
            db.MarkEntries.Add(new MarkEntry
            {
                TenantId = tenantId,
                AcademicYearId = year.Id,
                ExamTypeId = midTerm.Id,
                StudentId = students[i].Id,
                SubjectId = subjects[0].Id,
                MarksObtained = score,
                MaxMarks = 100m,
                GradeCode = grade,
                EnteredByUserId = teachers[0].UserId
            });
        }

        var welcomeNotice = new Notice
        {
            TenantId = tenantId,
            AuthorUserId = adminUser.Id,
            Title = "Welcome to Academic Year 2026-27",
            Body = "Classes begin on schedule. Please review the timetable and fee instalment dates inside ClassDesk.",
            IsPinned = true,
            PublishedAtUtc = now.AddDays(-2)
        };
        db.Notices.Add(welcomeNotice);
        db.NoticeTargets.Add(new NoticeTarget { NoticeId = welcomeNotice.Id, TargetType = NoticeTargetType.All });

        db.CalendarEvents.AddRange(
            new CalendarEvent { TenantId = tenantId, AcademicYearId = year.Id, Title = "Annual Sports Day", Type = CalendarEventType.Event, StartDate = today.AddDays(14), EndDate = today.AddDays(14) },
            new CalendarEvent { TenantId = tenantId, AcademicYearId = year.Id, Title = "Republic Day Holiday", Type = CalendarEventType.Holiday, StartDate = new DateOnly(2027, 1, 26), EndDate = new DateOnly(2027, 1, 26) });

        var tuition = new FeeHead { TenantId = tenantId, Code = "TUITION", Name = "Tuition Fee", IsRecurring = true };
        var admission = new FeeHead { TenantId = tenantId, Code = "ADMISSION", Name = "Admission Fee", IsRecurring = false };
        var examFee = new FeeHead { TenantId = tenantId, Code = "EXAM", Name = "Exam Fee", IsRecurring = true };
        var lab = new FeeHead { TenantId = tenantId, Code = "LAB", Name = "Lab Fee", IsRecurring = true };
        var library = new FeeHead { TenantId = tenantId, Code = "LIBRARY", Name = "Library Fee", IsRecurring = true };
        var transport = new FeeHead { TenantId = tenantId, Code = "TRANSPORT", Name = "Transport Fee", IsRecurring = true };
        db.FeeHeads.AddRange(tuition, admission, examFee, lab, library, transport);

        var fs9 = new FeeStructure { TenantId = tenantId, AcademicYearId = year.Id, ClassRoomId = grade9.Id, CurrencyCode = "INR", Frequency = FeeFrequency.Quarterly };
        var fs10 = new FeeStructure { TenantId = tenantId, AcademicYearId = year.Id, ClassRoomId = grade10.Id, CurrencyCode = "INR", Frequency = FeeFrequency.Quarterly };
        db.FeeStructures.AddRange(fs9, fs10);

        db.FeeInstalments.AddRange(
            new FeeInstalment { FeeStructureId = fs9.Id, FeeHeadId = tuition.Id, Label = "Q1 Tuition", AmountMinor = Money.FromMajor(12000), DueDate = today.AddDays(-15), SortOrder = 1 },
            new FeeInstalment { FeeStructureId = fs9.Id, FeeHeadId = tuition.Id, Label = "Q2 Tuition", AmountMinor = Money.FromMajor(12000), DueDate = today.AddDays(45), SortOrder = 2 },
            new FeeInstalment { FeeStructureId = fs10.Id, FeeHeadId = tuition.Id, Label = "Q1 Tuition", AmountMinor = Money.FromMajor(15000), DueDate = today.AddDays(-15), SortOrder = 1 },
            new FeeInstalment { FeeStructureId = fs10.Id, FeeHeadId = tuition.Id, Label = "Q2 Tuition", AmountMinor = Money.FromMajor(15000), DueDate = today.AddDays(45), SortOrder = 2 });

        var invSeq = 1001;
        var rcpSeq = 1001;
        for (var i = 0; i < 30; i++)
        {
            var isGrade9 = i < 15;
            var amountMinor = Money.FromMajor(isGrade9 ? 12000 : 15000);
            var isPaid = i % 3 == 0;
            var isPartial = i % 3 == 1;
            var paidMinor = isPaid ? amountMinor : isPartial ? Money.FromMajor(5000) : 0L;

            var invoice = new Invoice
            {
                TenantId = tenantId,
                InvoiceNumber = $"INV-2026-{invSeq++}",
                AcademicYearId = year.Id,
                StudentId = students[i].Id,
                CurrencyCode = "INR",
                IssueDate = today.AddDays(-30),
                DueDate = today.AddDays(-15),
                SubtotalMinor = amountMinor,
                TotalMinor = amountMinor,
                PaidMinor = paidMinor,
                Status = isPaid ? InvoiceStatus.Paid : isPartial ? InvoiceStatus.Partial : InvoiceStatus.Overdue
            };
            db.Invoices.Add(invoice);
            db.InvoiceItems.Add(new InvoiceItem { InvoiceId = invoice.Id, FeeHeadId = tuition.Id, Description = "Q1 Tuition Fee", AmountMinor = amountMinor, ItemType = InvoiceItemType.Fee });

            if (paidMinor > 0)
            {
                var mode = i % 2 == 0 ? PaymentMode.Razorpay : PaymentMode.Cash;
                var payment = new Payment
                {
                    TenantId = tenantId,
                    StudentId = students[i].Id,
                    Mode = mode,
                    AmountMinor = paidMinor,
                    CurrencyCode = "INR",
                    Status = PaymentStatus.Succeeded,
                    ReferenceNumber = $"REF-{202600 + i}",
                    IdempotencyKey = $"seed-pay-cd-{i}",
                    PaidAtUtc = now.AddDays(-18 + (i % 10)),
                    RecordedByUserId = mode == PaymentMode.Cash ? accountantUser.Id : students[i].UserId
                };
                db.Payments.Add(payment);
                db.PaymentAllocations.Add(new PaymentAllocation { PaymentId = payment.Id, InvoiceId = invoice.Id, AllocatedMinor = paidMinor, AllocatedAtUtc = payment.PaidAtUtc.Value });
                db.Receipts.Add(new Receipt { TenantId = tenantId, PaymentId = payment.Id, ReceiptNumber = $"RCP-2026-{rcpSeq++}", IssuedAtUtc = payment.PaidAtUtc.Value });
            }
        }
        invSequence.NextValue = invSeq;
        rcpSequence.NextValue = rcpSeq;

        db.Discounts.Add(new Discount
        {
            TenantId = tenantId,
            AcademicYearId = year.Id,
            StudentId = students[15].Id,
            FeeHeadId = tuition.Id,
            Kind = DiscountKind.Sibling,
            ValueType = DiscountValueType.Fixed,
            FixedAmountMinor = Money.FromMajor(6000),
            Reason = "Sibling enrolled in Grade 9 A",
            ApprovalStatus = ApprovalStatus.Pending,
            RequestedByUserId = accountantUser.Id
        });

        db.AuditLogs.Add(new AuditLog
        {
            TenantId = tenantId,
            ActorUserId = adminUser.Id,
            Action = "SYSTEM_SEEDED",
            EntityType = "System",
            EntityId = year.Id.ToString(),
            NewValuesJson = """{"tenant":"CLASSDESK","academicYear":"2026-27","students":30,"teachers":3,"classes":2}""",
            OccurredAtUtc = now
        });
    }

    private void SeedBrightMindsCoaching(
        Dictionary<string, Role> roles,
        string demoHash,
        DateTime now,
        DateOnly today,
        Guid tenantId)
    {
        db.NumberSequences.AddRange(
            new NumberSequence { TenantId = tenantId, Key = "INVOICE", Prefix = "BM-INV-", NextValue = 1003 },
            new NumberSequence { TenantId = tenantId, Key = "RECEIPT", Prefix = "BM-RCP-", NextValue = 1002 },
            new NumberSequence { TenantId = tenantId, Key = "ADMISSION", Prefix = "BM-2026-", NextValue = 1003 });

        db.Settings.AddRange(
            new Setting { TenantId = tenantId, Key = "school.profile", Category = "SCHOOL", Description = "Institute branding details", ValueJson = """{"name":"Bright Minds Coaching","city":"Mumbai","state":"Maharashtra","country":"India","currency":"INR","supportedLanguages":["en","hi","mr"]}""" },
            new Setting { TenantId = tenantId, Key = "attendance.mode", Category = "ATTENDANCE", ValueJson = "\"BOTH\"" },
            new Setting { TenantId = tenantId, Key = "attendance.lowThresholdPercent", Category = "ATTENDANCE", ValueJson = "75" },
            new Setting { TenantId = tenantId, Key = "attendance.teacherEditWindowHours", Category = "ATTENDANCE", ValueJson = "24" },
            new Setting { TenantId = tenantId, Key = "fees.partialPaymentEnabled", Category = "FEES", ValueJson = "true" },
            new Setting { TenantId = tenantId, Key = "fees.lateFinePerDayMinor", Category = "FEES", ValueJson = "5000" },
            new Setting { TenantId = tenantId, Key = "fees.makerCheckerDiscountThresholdMinor", Category = "FEES", ValueJson = "500000" },
            new Setting { TenantId = tenantId, Key = "exam.requireAdminApproval", Category = "EXAM", ValueJson = "false" });

        User CreateUser(string fullName, string email, string phone, params string[] roleCodes)
        {
            var u = new User
            {
                TenantId = tenantId,
                FullName = fullName,
                Email = email.ToLowerInvariant(),
                Phone = phone,
                PasswordHash = demoHash,
                MustChangePassword = false,
                IsActive = true,
                PreferredLanguage = "en"
            };
            foreach (var code in roleCodes)
                u.UserRoles.Add(new UserRole { UserId = u.Id, RoleId = roles[code].Id, AssignedAtUtc = now });
            db.Users.Add(u);
            return u;
        }

        var adminUser = CreateUser("Vikram Mehta", "admin@brightminds.school", "+919850000001", RoleCodes.Admin);
        var teacherUser = CreateUser("Nandini Rao", "teacher@brightminds.school", "+919850000101", RoleCodes.Teacher);

        var teacher = new Teacher
        {
            TenantId = tenantId,
            UserId = teacherUser.Id,
            EmployeeCode = "EMP-BM-01",
            FullName = "Nandini Rao",
            Qualification = "M.Sc. Physics, IIT Bombay",
            JoinedOn = new DateOnly(2024, 5, 1),
            IsActive = true
        };
        db.Teachers.Add(teacher);

        var year = new AcademicYear
        {
            TenantId = tenantId,
            Name = "2026-27",
            StartDate = new DateOnly(2026, 4, 1),
            EndDate = new DateOnly(2027, 3, 31),
            IsActive = true
        };
        db.AcademicYears.Add(year);

        var cls11 = new ClassRoom { TenantId = tenantId, Name = "Grade 11 Sci", SortOrder = 11 };
        var cls12 = new ClassRoom { TenantId = tenantId, Name = "Grade 12 Sci", SortOrder = 12 };
        db.ClassRooms.AddRange(cls11, cls12);

        var batch11 = new Section { TenantId = tenantId, ClassRoomId = cls11.Id, Name = "Batch A", Capacity = 30, ClassTeacherId = teacher.Id };
        var batch12 = new Section { TenantId = tenantId, ClassRoomId = cls12.Id, Name = "Batch A", Capacity = 30, ClassTeacherId = teacher.Id };
        db.Sections.AddRange(batch11, batch12);

        var phy = new Subject { TenantId = tenantId, Code = "PHY", Name = "Physics" };
        var chem = new Subject { TenantId = tenantId, Code = "CHEM", Name = "Chemistry" };
        var math = new Subject { TenantId = tenantId, Code = "MATH", Name = "Mathematics" };
        db.Subjects.AddRange(phy, chem, math);

        var cs11Phy = new ClassSubject { AcademicYearId = year.Id, ClassRoomId = cls11.Id, SubjectId = phy.Id, DefaultMaxMarks = 100m, DefaultPassMarks = 35m };
        db.ClassSubjects.AddRange(
            cs11Phy,
            new ClassSubject { AcademicYearId = year.Id, ClassRoomId = cls11.Id, SubjectId = chem.Id, DefaultMaxMarks = 100m, DefaultPassMarks = 35m },
            new ClassSubject { AcademicYearId = year.Id, ClassRoomId = cls11.Id, SubjectId = math.Id, DefaultMaxMarks = 100m, DefaultPassMarks = 35m });
        db.TeacherSubjectAssignments.Add(new TeacherSubjectAssignment { AcademicYearId = year.Id, TeacherId = teacher.Id, SectionId = batch11.Id, ClassSubjectId = cs11Phy.Id });

        var s1u = CreateUser("Riya Shah", "student1@brightminds.school", "+919851000001", RoleCodes.Student);
        var s2u = CreateUser("Kabir Malhotra", "student2@brightminds.school", "+919851000002", RoleCodes.Student);
        var s1 = new Student { TenantId = tenantId, UserId = s1u.Id, AdmissionNumber = "BM-2026-1001", FullName = "Riya Shah", Gender = Gender.Female, AdmittedOn = today.AddDays(-20), IsActive = true };
        var s2 = new Student { TenantId = tenantId, UserId = s2u.Id, AdmissionNumber = "BM-2026-1002", FullName = "Kabir Malhotra", Gender = Gender.Male, AdmittedOn = today.AddDays(-18), IsActive = true };
        db.Students.AddRange(s1, s2);

        db.StudentEnrollments.AddRange(
            new StudentEnrollment { StudentId = s1.Id, AcademicYearId = year.Id, ClassRoomId = cls11.Id, SectionId = batch11.Id, RollNumber = "01", Status = EnrollmentStatus.Active },
            new StudentEnrollment { StudentId = s2.Id, AcademicYearId = year.Id, ClassRoomId = cls11.Id, SectionId = batch11.Id, RollNumber = "02", Status = EnrollmentStatus.Active });

        var pUser = CreateUser("Sanjay Shah", "parent@brightminds.school", "+919853000001", RoleCodes.Parent);
        var parent = new Parent { TenantId = tenantId, UserId = pUser.Id, FullName = "Sanjay Shah", Occupation = "Business", Relation = "Father" };
        db.Parents.Add(parent);
        db.ParentStudents.Add(new ParentStudent { ParentId = parent.Id, StudentId = s1.Id, IsPrimaryContact = true });

        var scale = new GradeScale { TenantId = tenantId, Name = "Default Scale", IsDefault = true };
        db.GradeScales.Add(scale);
        db.GradeBands.AddRange(
            new GradeBand { GradeScaleId = scale.Id, Code = "A+", MinPercent = 90m, MaxPercent = 100m, Remark = "Outstanding", IsPassing = true },
            new GradeBand { GradeScaleId = scale.Id, Code = "A", MinPercent = 75m, MaxPercent = 89.99m, Remark = "Excellent", IsPassing = true },
            new GradeBand { GradeScaleId = scale.Id, Code = "B", MinPercent = 60m, MaxPercent = 74.99m, Remark = "Good", IsPassing = true },
            new GradeBand { GradeScaleId = scale.Id, Code = "C", MinPercent = 35m, MaxPercent = 59.99m, Remark = "Pass", IsPassing = true },
            new GradeBand { GradeScaleId = scale.Id, Code = "F", MinPercent = 0m, MaxPercent = 34.99m, Remark = "Fail", IsPassing = false });

        db.ExamTypes.AddRange(
            new ExamType { TenantId = tenantId, AcademicYearId = year.Id, Name = "Weekly Mock", WeightagePercent = 40m, SortOrder = 1 },
            new ExamType { TenantId = tenantId, AcademicYearId = year.Id, Name = "Grand Test", WeightagePercent = 60m, SortOrder = 2 });

        var tuition = new FeeHead { TenantId = tenantId, Code = "TUITION", Name = "Coaching Fee", IsRecurring = true };
        var studyMat = new FeeHead { TenantId = tenantId, Code = "MATERIAL", Name = "Study Material", IsRecurring = false };
        db.FeeHeads.AddRange(tuition, studyMat);

        var fs = new FeeStructure { TenantId = tenantId, AcademicYearId = year.Id, ClassRoomId = cls11.Id, CurrencyCode = "INR", Frequency = FeeFrequency.Quarterly };
        db.FeeStructures.Add(fs);
        db.FeeInstalments.Add(new FeeInstalment { FeeStructureId = fs.Id, FeeHeadId = tuition.Id, Label = "Term 1 Fee", AmountMinor = Money.FromMajor(25000), DueDate = today.AddDays(10), SortOrder = 1 });

        var inv1 = new Invoice { TenantId = tenantId, InvoiceNumber = "BM-INV-1001", AcademicYearId = year.Id, StudentId = s1.Id, CurrencyCode = "INR", IssueDate = today.AddDays(-10), DueDate = today.AddDays(10), SubtotalMinor = Money.FromMajor(25000), TotalMinor = Money.FromMajor(25000), PaidMinor = Money.FromMajor(25000), Status = InvoiceStatus.Paid };
        var inv2 = new Invoice { TenantId = tenantId, InvoiceNumber = "BM-INV-1002", AcademicYearId = year.Id, StudentId = s2.Id, CurrencyCode = "INR", IssueDate = today.AddDays(-10), DueDate = today.AddDays(10), SubtotalMinor = Money.FromMajor(25000), TotalMinor = Money.FromMajor(25000), PaidMinor = 0, Status = InvoiceStatus.Unpaid };
        db.Invoices.AddRange(inv1, inv2);
        db.InvoiceItems.AddRange(
            new InvoiceItem { InvoiceId = inv1.Id, FeeHeadId = tuition.Id, Description = "Term 1 Coaching Fee", AmountMinor = Money.FromMajor(25000), ItemType = InvoiceItemType.Fee },
            new InvoiceItem { InvoiceId = inv2.Id, FeeHeadId = tuition.Id, Description = "Term 1 Coaching Fee", AmountMinor = Money.FromMajor(25000), ItemType = InvoiceItemType.Fee });

        var pay = new Payment { TenantId = tenantId, StudentId = s1.Id, Mode = PaymentMode.Upi, AmountMinor = Money.FromMajor(25000), CurrencyCode = "INR", Status = PaymentStatus.Succeeded, ReferenceNumber = "BM-UPI-001", IdempotencyKey = "seed-pay-bm-1", PaidAtUtc = now.AddDays(-5), RecordedByUserId = adminUser.Id };
        db.Payments.Add(pay);
        db.PaymentAllocations.Add(new PaymentAllocation { PaymentId = pay.Id, InvoiceId = inv1.Id, AllocatedMinor = Money.FromMajor(25000), AllocatedAtUtc = pay.PaidAtUtc.Value });
        db.Receipts.Add(new Receipt { TenantId = tenantId, PaymentId = pay.Id, ReceiptNumber = "BM-RCP-1001", IssuedAtUtc = pay.PaidAtUtc.Value });

        var notice = new Notice
        {
            TenantId = tenantId,
            AuthorUserId = adminUser.Id,
            Title = "Welcome to Bright Minds Coaching 2026-27",
            Body = "JEE/NEET Foundation Batch A begins Monday at 7:00 AM.",
            IsPinned = true,
            PublishedAtUtc = now.AddDays(-1)
        };
        db.Notices.Add(notice);
        db.NoticeTargets.Add(new NoticeTarget { NoticeId = notice.Id, TargetType = NoticeTargetType.All });

        db.AuditLogs.Add(new AuditLog
        {
            TenantId = tenantId,
            ActorUserId = adminUser.Id,
            Action = "SYSTEM_SEEDED",
            EntityType = "System",
            EntityId = year.Id.ToString(),
            NewValuesJson = """{"tenant":"BRIGHT","academicYear":"2026-27","students":2,"teachers":1,"classes":2}""",
            OccurredAtUtc = now
        });
    }
}
