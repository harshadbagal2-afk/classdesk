using System.Text.Json;
using ClassDesk.Application.Common.Helpers;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.Learning;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Homework;

public sealed record AssignmentDto(
    Guid Id,
    Guid AcademicYearId,
    Guid SectionId,
    string ClassRoomName,
    string SectionName,
    Guid SubjectId,
    string SubjectName,
    Guid TeacherId,
    string TeacherName,
    string Title,
    string Description,
    DateTime DueAtUtc,
    decimal? MaxMarks,
    Guid? AttachmentId,
    string? AttachmentName,
    int SubmittedCount,
    int TotalStudents,
    string? MyStatus = null,
    decimal? MyMarks = null,
    // The viewing student's own submission (students, and parents for their child). Null for staff.
    string? MyFeedback = null,
    DateTime? MySubmittedAtUtc = null,
    string? MyAnswerText = null);

public sealed record CreateAssignmentRequest(
    Guid AcademicYearId,
    Guid SectionId,
    Guid SubjectId,
    string Title,
    string Description,
    DateTime DueAtUtc,
    decimal? MaxMarks = null);

public sealed record SubmissionRosterItemDto(
    Guid StudentId,
    string FullName,
    string RollNumber,
    string AdmissionNumber,
    Guid? SubmissionId,
    string Status, // PENDING | SUBMITTED | LATE | GRADED
    string? AnswerText,
    Guid? AttachmentId,
    string? AttachmentName,
    DateTime? SubmittedAtUtc,
    decimal? MarksObtained,
    string? Feedback);

public sealed record GradeSubmissionRequest(decimal? MarksObtained, string? Feedback);

public sealed class CreateAssignmentValidator : AbstractValidator<CreateAssignmentRequest>
{
    public CreateAssignmentValidator()
    {
        RuleFor(x => x.AcademicYearId).NotEmpty();
        RuleFor(x => x.SectionId).NotEmpty();
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(180);
        RuleFor(x => x.Description).NotEmpty().WithMessage("Enter the homework instructions.")
            .MaximumLength(4000).WithName("Instructions");
        RuleFor(x => x.MaxMarks).GreaterThan(0).When(x => x.MaxMarks.HasValue);
    }
}

public interface IHomeworkService
{
    Task<IReadOnlyList<AssignmentDto>> ListAsync(Guid? academicYearId = null, Guid? sectionId = null, Guid? subjectId = null, CancellationToken ct = default);
    Task<AssignmentDto> CreateAsync(CreateAssignmentRequest request, Stream? file, string? fileName, string? contentType, long fileLen, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<SubmissionRosterItemDto>> GetSubmissionsAsync(Guid assignmentId, CancellationToken ct = default);
    Task<SubmissionRosterItemDto> SubmitAsync(Guid assignmentId, string? answerText, Stream? file, string? fileName, string? contentType, long fileLen, CancellationToken ct = default);
    Task<SubmissionRosterItemDto> GradeAsync(Guid submissionId, GradeSubmissionRequest request, CancellationToken ct = default);
    Task<(Stream Content, string ContentType, string FileName)> DownloadAttachmentAsync(Guid attachmentId, CancellationToken ct = default);
}

public sealed class HomeworkService(
    IAppDbContext db,
    IFileStorageService fileStorage,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    INotificationSender notificationSender) : IHomeworkService
{
    public async Task<IReadOnlyList<AssignmentDto>> ListAsync(Guid? academicYearId = null, Guid? sectionId = null, Guid? subjectId = null, CancellationToken ct = default)
    {
        var yearId = academicYearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => y.Id).FirstAsync(ct);
        var uid = currentUser.UserId;
        Guid? currentStudentId = null;

        var q = db.Assignments.AsNoTracking()
            .Include(a => a.Section).ThenInclude(s => s.ClassRoom)
            .Include(a => a.Subject)
            .Include(a => a.Teacher)
            .Include(a => a.Attachment)
            .Include(a => a.Submissions)
            .Where(a => a.AcademicYearId == yearId);

        if (currentUser.IsInRole(RoleCodes.Student) && !TeacherScopeHelper.IsAdmin(currentUser))
        {
            var student = await db.Students.FirstOrDefaultAsync(s => s.UserId == uid, ct);
            if (student is null) return [];
            currentStudentId = student.Id;
            var mySecId = await db.StudentEnrollments
                .Where(e => e.StudentId == student.Id && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active)
                .Select(e => (Guid?)e.SectionId).FirstOrDefaultAsync(ct);
            if (!mySecId.HasValue) return [];
            q = q.Where(a => a.SectionId == mySecId.Value);
        }
        else if (currentUser.IsInRole(RoleCodes.Parent) && !TeacherScopeHelper.IsAdmin(currentUser) && !TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var childIds = await db.ParentStudents.Where(ps => ps.Parent.UserId == uid).Select(ps => ps.StudentId).ToListAsync(ct);
            var childSecIds = await db.StudentEnrollments
                .Where(e => childIds.Contains(e.StudentId) && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active)
                .Select(e => e.SectionId).Distinct().ToListAsync(ct);
            if (childSecIds.Count == 0) return [];
            if (sectionId.HasValue && !childSecIds.Contains(sectionId.Value))
                throw new DomainException("HOMEWORK_SCOPE_DENIED", "You can only view homework for your linked children's sections.", 403);
            q = sectionId.HasValue ? q.Where(a => a.SectionId == sectionId.Value) : q.Where(a => childSecIds.Contains(a.SectionId));
        }
        else if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
            var secList = scope.SectionIds.ToList();
            if (sectionId.HasValue)
            {
                if (!scope.CanAccessSection(sectionId.Value))
                    throw new DomainException("HOMEWORK_SCOPE_DENIED", "You can only view homework for your assigned sections.", 403);
                q = q.Where(a => a.SectionId == sectionId.Value);
            }
            else
            {
                q = q.Where(a => a.TeacherId == scope.TeacherId || secList.Contains(a.SectionId));
            }
        }
        else if (sectionId.HasValue)
        {
            q = q.Where(a => a.SectionId == sectionId.Value);
        }

        if (subjectId.HasValue) q = q.Where(a => a.SubjectId == subjectId.Value);

        var items = await q.OrderByDescending(a => a.DueAtUtc).ToListAsync(ct);
        var sectionIds = items.Select(a => a.SectionId).Distinct().ToList();
        var sectionCounts = await db.StudentEnrollments.AsNoTracking()
            .Where(e => e.AcademicYearId == yearId && sectionIds.Contains(e.SectionId) && e.Status == EnrollmentStatus.Active)
            .GroupBy(e => e.SectionId)
            .Select(g => new { SectionId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SectionId, x => x.Count, ct);

        return items.Select(a =>
        {
            var mySub = currentStudentId.HasValue ? a.Submissions.FirstOrDefault(s => s.StudentId == currentStudentId.Value) : null;
            return new AssignmentDto(
                a.Id, a.AcademicYearId, a.SectionId, a.Section.ClassRoom.Name, a.Section.Name,
                a.SubjectId, a.Subject.Name, a.TeacherId, a.Teacher.FullName,
                a.Title, a.Description, a.DueAtUtc, a.MaxMarks,
                a.AttachmentId, a.Attachment?.OriginalFileName,
                a.Submissions.Count, sectionCounts.GetValueOrDefault(a.SectionId, 0),
                currentStudentId.HasValue ? (mySub?.Status.ToString().ToUpperInvariant() ?? "PENDING") : null,
                mySub?.MarksObtained,
                mySub?.Feedback,
                mySub?.SubmittedAtUtc,
                mySub?.AnswerText);
        }).ToList();
    }

    public async Task<AssignmentDto> CreateAsync(CreateAssignmentRequest request, Stream? file, string? fileName, string? contentType, long fileLen, CancellationToken ct = default)
    {
        var userId = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var teacher = await db.Teachers.FirstOrDefaultAsync(t => t.UserId == userId, ct);
        if (teacher is null)
        {
            if (currentUser.IsInRole(RoleCodes.Admin) || currentUser.IsInRole(RoleCodes.SuperAdmin))
                teacher = await db.Teachers.FirstAsync(ct);
            else
                throw new DomainException("TEACHER_REQUIRED", "Only teachers or admins can post homework.", 403);
        }

        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, request.AcademicYearId, ct);
            if (!scope.CanTeachSubjectInSection(request.SectionId, request.SubjectId))
                throw new DomainException("HOMEWORK_SCOPE_DENIED", "You can only post homework for subjects and sections assigned to you.", 403);
        }

        Guid? attachmentId = null;
        if (file is not null && fileLen > 0 && !string.IsNullOrWhiteSpace(fileName))
        {
            var att = await AttachmentHelper.SaveValidatedAttachmentAsync(db, fileStorage, file, fileName, contentType ?? "application/octet-stream", fileLen, userId, ct);
            attachmentId = att.Id;
        }

        var assignment = new Assignment
        {
            AcademicYearId = request.AcademicYearId,
            SectionId = request.SectionId,
            SubjectId = request.SubjectId,
            TeacherId = teacher.Id,
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            DueAtUtc = request.DueAtUtc.Kind == DateTimeKind.Utc ? request.DueAtUtc : DateTime.SpecifyKind(request.DueAtUtc, DateTimeKind.Utc),
            MaxMarks = request.MaxMarks,
            AttachmentId = attachmentId
        };
        db.Assignments.Add(assignment);

        // Notify students in section
        var studentUserIds = await db.StudentEnrollments.AsNoTracking()
            .Where(e => e.AcademicYearId == request.AcademicYearId && e.SectionId == request.SectionId && e.Status == EnrollmentStatus.Active)
            .Select(e => e.Student.UserId).Distinct().ToListAsync(ct);

        foreach (var sid in studentUserIds)
        {
            await notificationSender.SendAsync(sid, NotificationChannel.Push,
                $"New Homework: {assignment.Title}",
                $"Due {assignment.DueAtUtc:yyyy-MM-dd HH:mm} UTC.",
                dedupKey: $"hw-new:{assignment.Id}:{sid}", ct: ct);
        }

        Audit("HOMEWORK_CREATED", nameof(Assignment), assignment.Id.ToString(), null, new { assignment.Title, assignment.SectionId, assignment.DueAtUtc });
        await db.SaveChangesAsync(ct);

        return (await ListAsync(assignment.AcademicYearId, assignment.SectionId, assignment.SubjectId, ct)).First(a => a.Id == assignment.Id);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.Assignments.FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new DomainException("ASSIGNMENT_NOT_FOUND", "Assignment not found.", 404);
        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, entity.AcademicYearId, ct);
            if (entity.TeacherId != scope.TeacherId && !scope.ClassTeacherSectionIds.Contains(entity.SectionId))
                throw new DomainException("HOMEWORK_SCOPE_DENIED", "You can only delete your own or your class section's homework.", 403);
        }
        db.Assignments.Remove(entity);
        Audit("HOMEWORK_DELETED", nameof(Assignment), id.ToString(), new { entity.Title }, null);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SubmissionRosterItemDto>> GetSubmissionsAsync(Guid assignmentId, CancellationToken ct = default)
    {
        var assignment = await db.Assignments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == assignmentId, ct)
            ?? throw new DomainException("ASSIGNMENT_NOT_FOUND", "Assignment not found.", 404);

        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, assignment.AcademicYearId, ct);
            if (assignment.TeacherId != scope.TeacherId && !scope.CanAccessSection(assignment.SectionId))
                throw new DomainException("HOMEWORK_SCOPE_DENIED", "You can only view submissions for your assigned sections.", 403);
        }

        var enrollments = await db.StudentEnrollments.AsNoTracking()
            .Include(e => e.Student)
            .Where(e => e.AcademicYearId == assignment.AcademicYearId && e.SectionId == assignment.SectionId && e.Status == EnrollmentStatus.Active)
            .OrderBy(e => e.RollNumber).ToListAsync(ct);

        var subs = await db.Submissions.AsNoTracking()
            .Include(s => s.Attachment)
            .Where(s => s.AssignmentId == assignmentId)
            .ToDictionaryAsync(s => s.StudentId, ct);

        return enrollments.Select(e =>
        {
            subs.TryGetValue(e.StudentId, out var s);
            return new SubmissionRosterItemDto(
                e.StudentId, e.Student.FullName, e.RollNumber, e.Student.AdmissionNumber,
                s?.Id, s?.Status.ToString().ToUpperInvariant() ?? "PENDING",
                s?.AnswerText, s?.AttachmentId, s?.Attachment?.OriginalFileName,
                s?.SubmittedAtUtc, s?.MarksObtained, s?.Feedback);
        }).ToList();
    }

    public async Task<SubmissionRosterItemDto> SubmitAsync(Guid assignmentId, string? answerText, Stream? file, string? fileName, string? contentType, long fileLen, CancellationToken ct = default)
    {
        var userId = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var student = await db.Students.FirstOrDefaultAsync(s => s.UserId == userId, ct)
            ?? throw new DomainException("STUDENT_REQUIRED", "Only students can submit homework.", 403);

        var assignment = await db.Assignments.FirstOrDefaultAsync(a => a.Id == assignmentId, ct)
            ?? throw new DomainException("ASSIGNMENT_NOT_FOUND", "Assignment not found.", 404);

        var enrolled = await db.StudentEnrollments.AnyAsync(e =>
            e.StudentId == student.Id && e.AcademicYearId == assignment.AcademicYearId && e.SectionId == assignment.SectionId && e.Status == EnrollmentStatus.Active, ct);
        if (!enrolled)
            throw new DomainException("WRONG_SECTION", "This assignment is not assigned to your class.", 403);

        if (string.IsNullOrWhiteSpace(answerText) && (file is null || fileLen == 0))
            throw new DomainException("EMPTY_SUBMISSION", "Write an answer or attach a file before submitting.", 400);

        Guid? attId = null;
        if (file is not null && fileLen > 0 && !string.IsNullOrWhiteSpace(fileName))
        {
            var att = await AttachmentHelper.SaveValidatedAttachmentAsync(db, fileStorage, file, fileName, contentType ?? "application/octet-stream", fileLen, userId, ct);
            attId = att.Id;
        }

        var now = clock.UtcNow;
        var status = now > assignment.DueAtUtc ? SubmissionStatus.Late : SubmissionStatus.Submitted;
        var sub = await db.Submissions.FirstOrDefaultAsync(s => s.AssignmentId == assignmentId && s.StudentId == student.Id, ct);
        if (sub is null)
        {
            sub = new Submission
            {
                AssignmentId = assignmentId,
                StudentId = student.Id,
                AnswerText = answerText?.Trim(),
                AttachmentId = attId,
                SubmittedAtUtc = now,
                Status = status
            };
            db.Submissions.Add(sub);
        }
        else
        {
            sub.AnswerText = answerText?.Trim() ?? sub.AnswerText;
            if (attId.HasValue) sub.AttachmentId = attId;
            sub.SubmittedAtUtc = now;
            sub.Status = status;
        }

        await db.SaveChangesAsync(ct);
        return (await GetSubmissionsAsync(assignmentId, ct)).First(x => x.StudentId == student.Id);
    }

    public async Task<SubmissionRosterItemDto> GradeAsync(Guid submissionId, GradeSubmissionRequest request, CancellationToken ct = default)
    {
        var sub = await db.Submissions.Include(s => s.Assignment).Include(s => s.Student).FirstOrDefaultAsync(s => s.Id == submissionId, ct)
            ?? throw new DomainException("SUBMISSION_NOT_FOUND", "Submission not found.", 404);

        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, sub.Assignment.AcademicYearId, ct);
            if (sub.Assignment.TeacherId != scope.TeacherId && !scope.CanAccessSection(sub.Assignment.SectionId))
                throw new DomainException("HOMEWORK_SCOPE_DENIED", "You can only grade submissions for your own assignments or assigned sections.", 403);
        }

        if (sub.Assignment.MaxMarks.HasValue && request.MarksObtained > sub.Assignment.MaxMarks.Value)
            throw new DomainException("MARKS_EXCEED_MAX", $"Marks cannot exceed {sub.Assignment.MaxMarks.Value}.", 400);

        sub.MarksObtained = request.MarksObtained;
        sub.Feedback = request.Feedback?.Trim();
        sub.Status = SubmissionStatus.Graded;
        sub.GradedAtUtc = clock.UtcNow;

        await notificationSender.SendAsync(sub.Student.UserId, NotificationChannel.Push,
            $"Homework Graded: {sub.Assignment.Title}",
            $"Your submission has been graded{(request.MarksObtained.HasValue ? $" ({request.MarksObtained}/{sub.Assignment.MaxMarks})" : "")}.",
            ct: ct);

        Audit("HOMEWORK_GRADED", nameof(Submission), sub.Id.ToString(), null, new { sub.MarksObtained, sub.Feedback });
        await db.SaveChangesAsync(ct);

        return (await GetSubmissionsAsync(sub.AssignmentId, ct)).First(x => x.StudentId == sub.StudentId);
    }

    public async Task<(Stream Content, string ContentType, string FileName)> DownloadAttachmentAsync(Guid attachmentId, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var att = await db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == attachmentId, ct)
            ?? throw new DomainException("ATTACHMENT_NOT_FOUND", "File not found.", 404);

        var allowed = await CanAccessAttachmentAsync(att, uid, ct);
        if (!allowed)
            throw new DomainException("ATTACHMENT_ACCESS_DENIED", "You do not have permission to download this file.", 403);

        var stream = await fileStorage.OpenReadAsync(att.StorageKey, ct);
        return (stream, att.ContentType, att.OriginalFileName);
    }

    private async Task<bool> CanAccessAttachmentAsync(Attachment att, Guid uid, CancellationToken ct)
    {
        if (TeacherScopeHelper.IsAdmin(currentUser)) return true;

        var isTeacher = TeacherScopeHelper.IsScopedTeacher(currentUser);
        var isStudent = currentUser.IsInRole(RoleCodes.Student);
        var isParent = currentUser.IsInRole(RoleCodes.Parent);
        var isAccountant = currentUser.IsInRole(RoleCodes.Accountant);
        var activeYearId = await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);

        TeacherScope? teacherScope = null;
        async Task<TeacherScope?> GetScopeAsync(Guid yearId)
        {
            if (!isTeacher) return null;
            return await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
        }

        var student = isStudent ? await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid, ct) : null;
        var childIds = isParent
            ? await db.ParentStudents.AsNoTracking().Where(ps => ps.Parent.UserId == uid).Select(ps => ps.StudentId).ToListAsync(ct)
            : [];

        // 1. Homework assignment attachments
        var assignment = await db.Assignments.AsNoTracking().FirstOrDefaultAsync(a => a.AttachmentId == att.Id, ct);
        if (assignment is not null)
        {
            if (isTeacher)
            {
                teacherScope = await GetScopeAsync(assignment.AcademicYearId);
                if (teacherScope is not null && (assignment.TeacherId == teacherScope.TeacherId || teacherScope.CanAccessSection(assignment.SectionId)))
                    return true;
            }
            if (student is not null && await db.StudentEnrollments.AnyAsync(e => e.StudentId == student.Id && e.AcademicYearId == assignment.AcademicYearId && e.SectionId == assignment.SectionId && e.Status == EnrollmentStatus.Active, ct))
                return true;
            if (childIds.Count > 0 && await db.StudentEnrollments.AnyAsync(e => childIds.Contains(e.StudentId) && e.AcademicYearId == assignment.AcademicYearId && e.SectionId == assignment.SectionId && e.Status == EnrollmentStatus.Active, ct))
                return true;
            return false;
        }

        // 2. Homework submission attachments
        var submission = await db.Submissions.AsNoTracking().Include(s => s.Assignment).FirstOrDefaultAsync(s => s.AttachmentId == att.Id, ct);
        if (submission is not null)
        {
            if (student is not null && submission.StudentId == student.Id) return true;
            if (childIds.Contains(submission.StudentId)) return true;
            if (isTeacher)
            {
                teacherScope = await GetScopeAsync(submission.Assignment.AcademicYearId);
                if (teacherScope is not null && (submission.Assignment.TeacherId == teacherScope.TeacherId || teacherScope.CanAccessSection(submission.Assignment.SectionId)))
                    return true;
            }
            return false;
        }

        // 3. Notice attachments
        var notice = await db.Notices.AsNoTracking().Include(n => n.Targets).FirstOrDefaultAsync(n => n.AttachmentId == att.Id, ct);
        if (notice is not null)
        {
            if (notice.AuthorUserId == uid) return true;
            var roles = currentUser.Roles;
            var visStudents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var visClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var visSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var lookupStudentIds = childIds.ToList();
            if (student is not null) lookupStudentIds.Add(student.Id);
            foreach (var sid in lookupStudentIds) visStudents.Add(sid.ToString());
            if (activeYearId.HasValue && lookupStudentIds.Count > 0)
            {
                var ens = await db.StudentEnrollments.AsNoTracking()
                    .Where(e => lookupStudentIds.Contains(e.StudentId) && e.AcademicYearId == activeYearId.Value && e.Status == EnrollmentStatus.Active)
                    .Select(e => new { e.ClassRoomId, e.SectionId }).ToListAsync(ct);
                foreach (var en in ens)
                {
                    visClasses.Add(en.ClassRoomId.ToString());
                    visSections.Add(en.SectionId.ToString());
                }
            }
            if (isTeacher && activeYearId.HasValue)
            {
                teacherScope = await GetScopeAsync(activeYearId.Value);
                if (teacherScope is not null)
                {
                    foreach (var sid in teacherScope.SectionIds) visSections.Add(sid.ToString());
                    foreach (var cid in teacherScope.ClassRoomIds) visClasses.Add(cid.ToString());
                }
            }
            return notice.Targets.Any(t =>
                t.TargetType == NoticeTargetType.All ||
                (t.TargetType == NoticeTargetType.Role && t.TargetValue != null && roles.Contains(t.TargetValue, StringComparer.OrdinalIgnoreCase)) ||
                (t.TargetType == NoticeTargetType.Class && t.TargetValue != null && visClasses.Contains(t.TargetValue)) ||
                (t.TargetType == NoticeTargetType.Section && t.TargetValue != null && visSections.Contains(t.TargetValue)) ||
                (t.TargetType == NoticeTargetType.Student && t.TargetValue != null && visStudents.Contains(t.TargetValue)));
        }

        // 4. Study material attachments
        var material = await db.StudyMaterials.AsNoTracking().FirstOrDefaultAsync(m => m.AttachmentId == att.Id, ct);
        if (material is not null)
        {
            if (isTeacher)
            {
                teacherScope = await GetScopeAsync(material.AcademicYearId);
                if (teacherScope is not null && (material.TeacherId == teacherScope.TeacherId || teacherScope.CanAccessSection(material.SectionId)))
                    return true;
            }
            if (student is not null && await db.StudentEnrollments.AnyAsync(e => e.StudentId == student.Id && e.AcademicYearId == material.AcademicYearId && e.SectionId == material.SectionId && e.Status == EnrollmentStatus.Active, ct))
                return true;
            if (childIds.Count > 0 && await db.StudentEnrollments.AnyAsync(e => childIds.Contains(e.StudentId) && e.AcademicYearId == material.AcademicYearId && e.SectionId == material.SectionId && e.Status == EnrollmentStatus.Active, ct))
                return true;
            return false;
        }

        // 5. Question Bank & Exam Question images (STRICT: never expose to students before exam StartsAtUtc!)
        var examQuestions = await db.ExamQuestions.AsNoTracking()
            .Include(eq => eq.Exam)
            .Where(eq => eq.ImageAttachmentId == att.Id).ToListAsync(ct);
        var bankQuestion = await db.Questions.AsNoTracking().FirstOrDefaultAsync(q => q.ImageAttachmentId == att.Id, ct);
        if (examQuestions.Count > 0 || bankQuestion is not null)
        {
            if (isTeacher)
            {
                if (bankQuestion is not null)
                {
                    var tid = await db.Teachers.Where(t => t.UserId == uid && t.IsActive).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
                    if (tid.HasValue && bankQuestion.CreatedByTeacherId == tid.Value) return true;
                }
                if (activeYearId.HasValue)
                {
                    teacherScope = await GetScopeAsync(activeYearId.Value);
                    if (teacherScope is not null && (
                        examQuestions.Any(eq => eq.Exam.CreatedByTeacherId == teacherScope.TeacherId || teacherScope.CanAccessSection(eq.Exam.SectionId)) ||
                        (bankQuestion is not null && await db.TeacherSubjectAssignments.AnyAsync(a => a.AcademicYearId == activeYearId.Value && a.TeacherId == teacherScope.TeacherId && a.ClassSubject.SubjectId == bankQuestion.SubjectId, ct))))
                        return true;
                }
            }
            if (student is not null && examQuestions.Count > 0)
            {
                var now = clock.UtcNow;
                var liveExams = examQuestions
                    .Select(eq => eq.Exam)
                    .Where(e => (e.Status == ExamStatus.Published || e.Status == ExamStatus.Closed) && e.StartsAtUtc <= now)
                    .ToList();
                foreach (var ex in liveExams)
                {
                    if (await db.StudentEnrollments.AnyAsync(e => e.StudentId == student.Id && e.AcademicYearId == ex.AcademicYearId && e.SectionId == ex.SectionId && e.Status == EnrollmentStatus.Active, ct))
                        return true;
                }
            }
            return false;
        }

        // 6. Student photo attachment
        var photoStudent = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.PhotoAttachmentId == att.Id, ct);
        if (photoStudent is not null)
        {
            if (isAccountant) return true;
            if (photoStudent.UserId == uid) return true;
            if (childIds.Contains(photoStudent.Id)) return true;
            if (isTeacher && activeYearId.HasValue)
            {
                teacherScope = await GetScopeAsync(activeYearId.Value);
                if (teacherScope is not null)
                {
                    var secList = teacherScope.SectionIds.ToList();
                    return await db.StudentEnrollments.AnyAsync(e => e.StudentId == photoStudent.Id && e.AcademicYearId == activeYearId.Value && secList.Contains(e.SectionId), ct);
                }
            }
            return false;
        }

        // 7. Unlinked attachment — uploader only
        return att.UploadedByUserId == uid;
    }

    private void Audit(string action, string entityType, string entityId, object? oldVal, object? newVal) =>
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
