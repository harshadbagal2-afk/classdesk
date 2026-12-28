using System.Text.Json;
using ClassDesk.Application.Common.Helpers;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Features.Marks;
using ClassDesk.Domain.Entities.Learning;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Exams;

public sealed record OptionSnapshot(string Id, string Text, bool IsCorrect);
public sealed record StudentOptionDto(string Id, string Text);

public sealed record QuestionOptionInput(string Text, bool IsCorrect);
public sealed record CreateQuestionRequest(
    Guid SubjectId,
    QuestionType Type,
    string Prompt,
    decimal DefaultMarks,
    decimal DefaultNegativeMarks,
    string? Difficulty,
    IReadOnlyList<QuestionOptionInput> Options);

public sealed record QuestionDto(
    Guid Id,
    Guid SubjectId,
    string SubjectName,
    QuestionType Type,
    string Prompt,
    decimal DefaultMarks,
    decimal DefaultNegativeMarks,
    string? Difficulty,
    Guid? ImageAttachmentId,
    IReadOnlyList<OptionSnapshot> Options);

public sealed record ExamQuestionInput(Guid QuestionId, decimal Marks, decimal NegativeMarks);
public sealed record CreateExamRequest(
    Guid AcademicYearId,
    Guid ExamTypeId,
    Guid SectionId,
    Guid SubjectId,
    string Title,
    string? Instructions,
    DateTime StartsAtUtc,
    DateTime EndsAtUtc,
    int DurationMinutes,
    decimal PassingMarks,
    bool NegativeMarkingEnabled,
    bool ShuffleQuestions,
    bool ShuffleOptions,
    int MaxViolationsBeforeAutoSubmit,
    IReadOnlyList<ExamQuestionInput> Questions);

public sealed record ExamSummaryDto(
    Guid Id,
    Guid AcademicYearId,
    Guid ExamTypeId,
    string ExamTypeName,
    Guid SectionId,
    string ClassRoomName,
    string SectionName,
    Guid SubjectId,
    string SubjectName,
    string Title,
    string? Instructions,
    DateTime StartsAtUtc,
    DateTime EndsAtUtc,
    int DurationMinutes,
    decimal TotalMarks,
    decimal PassingMarks,
    bool NegativeMarkingEnabled,
    int QuestionCount,
    int AttemptCount,
    int MaxViolationsBeforeAutoSubmit,
    ExamStatus Status,
    string? MyAttemptStatus = null,
    decimal? MyFinalScore = null);

public sealed record StudentExamQuestionDto(
    Guid ExamQuestionId,
    QuestionType Type,
    string Prompt,
    decimal Marks,
    decimal NegativeMarks,
    Guid? ImageAttachmentId,
    IReadOnlyList<StudentOptionDto> Options,
    IReadOnlyList<string> SavedSelectedOptionIds,
    string? SavedTextAnswer,
    bool MarkedForReview);

public sealed record StartExamResponse(
    Guid AttemptId,
    Guid ExamId,
    string ExamTitle,
    DateTime ServerNowUtc,
    DateTime ServerDeadlineAtUtc,
    int RemainingSeconds,
    int ViolationCount,
    int MaxViolationsBeforeAutoSubmit,
    bool Resumed,
    IReadOnlyList<StudentExamQuestionDto> Questions);

public sealed record SaveAnswerRequest(
    Guid ExamQuestionId,
    IReadOnlyList<string>? SelectedOptionIds,
    string? TextAnswer,
    bool MarkedForReview);

public sealed record SyncAnswersRequest(IReadOnlyList<SaveAnswerRequest> Answers);
public sealed record LogViolationRequest(ViolationType Type, string? Details = null);
public sealed record LogViolationResponse(int ViolationCount, int MaxAllowed, bool AutoSubmitted);

public sealed record AttemptSubmitResultDto(
    Guid AttemptId,
    ExamAttemptStatus Status,
    decimal AutoScore,
    decimal? ManualScore,
    decimal? FinalScore,
    decimal TotalMarks,
    bool AwaitingManualGrading);

public sealed record ExamAttemptSummaryDto(
    Guid AttemptId,
    Guid StudentId,
    string StudentName,
    string AdmissionNumber,
    int AttemptNumber,
    ExamAttemptStatus Status,
    DateTime StartedAtUtc,
    DateTime ServerDeadlineAtUtc,
    DateTime? SubmittedAtUtc,
    int ViolationCount,
    decimal? AutoScore,
    decimal? ManualScore,
    decimal? FinalScore);

public sealed record AttemptAnswerReviewDto(
    Guid ExamQuestionId,
    QuestionType Type,
    string Prompt,
    decimal MaxMarks,
    IReadOnlyList<OptionSnapshot> Options,
    IReadOnlyList<string> SelectedOptionIds,
    string? TextAnswer,
    decimal? AwardedMarks,
    string? TeacherComment);

public sealed record AttemptViolationDto(ViolationType Type, string? Details, DateTime OccurredAtUtc);

public sealed record AttemptReviewDto(
    ExamAttemptSummaryDto Summary,
    IReadOnlyList<AttemptAnswerReviewDto> Answers,
    IReadOnlyList<AttemptViolationDto> Violations);

public sealed record ManualGradeItem(Guid ExamQuestionId, decimal AwardedMarks, string? TeacherComment);
public sealed record ManualGradeRequest(IReadOnlyList<ManualGradeItem> Grades);

public sealed record QuestionAccuracyDto(Guid ExamQuestionId, string Prompt, QuestionType Type, int AnsweredCount, int CorrectCount, decimal CorrectPercent);
public sealed record ExamAnalyticsDto(
    Guid ExamId,
    string Title,
    int AttemptCount,
    int GradedCount,
    decimal AverageScore,
    decimal HighestScore,
    decimal LowestScore,
    decimal PassPercentage,
    IReadOnlyList<QuestionAccuracyDto> QuestionStats);

public sealed class CreateExamValidator : AbstractValidator<CreateExamRequest>
{
    public CreateExamValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(180);
        RuleFor(x => x.EndsAtUtc).GreaterThan(x => x.StartsAtUtc).WithMessage("End time must be after start time.");
        RuleFor(x => x.DurationMinutes).InclusiveBetween(1, 360);
        RuleFor(x => x.MaxViolationsBeforeAutoSubmit).InclusiveBetween(1, 50);
        RuleFor(x => x.Questions).NotEmpty().WithMessage("Add at least one question to the exam.");
    }
}

public static class ExamGrader
{
    public static bool IsObjective(QuestionType type) =>
        type is QuestionType.SingleChoice or QuestionType.MultipleChoice or QuestionType.TrueFalse;

    /// <summary>
    /// Grades objective questions with optional negative marking. Returns null for Short/Long answer (manual checking).
    /// </summary>
    public static decimal? ScoreAnswer(
        QuestionType type,
        decimal marks,
        decimal negativeMarks,
        bool negativeMarkingEnabled,
        IReadOnlyList<OptionSnapshot> options,
        IReadOnlyList<string> selectedOptionIds)
    {
        if (!IsObjective(type)) return null;
        if (selectedOptionIds.Count == 0) return 0m;

        var correctIds = options.Where(o => o.IsCorrect).Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        var chosenIds = selectedOptionIds.ToHashSet(StringComparer.Ordinal);

        var isCorrect = correctIds.Count > 0 && correctIds.SetEquals(chosenIds);
        if (isCorrect) return marks;

        return negativeMarkingEnabled ? -Math.Abs(negativeMarks) : 0m;
    }

    public static List<T> DeterministicShuffle<T>(IReadOnlyList<T> source, string seed)
    {
        var list = source.ToList();
        var rng = new Random(seed.GetHashCode(StringComparison.Ordinal));
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }
}

public interface IOnlineExamService
{
    Task<IReadOnlyList<QuestionDto>> GetQuestionsAsync(Guid? subjectId = null, CancellationToken ct = default);
    Task<QuestionDto> CreateQuestionAsync(CreateQuestionRequest request, Stream? image, string? fileName, string? contentType, long fileLen, CancellationToken ct = default);
    Task DeleteQuestionAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<ExamSummaryDto>> ListExamsAsync(Guid? academicYearId = null, Guid? sectionId = null, CancellationToken ct = default);
    Task<IReadOnlyList<ExamSummaryDto>> ListMyExamsAsync(CancellationToken ct = default);
    Task<ExamSummaryDto> CreateExamAsync(CreateExamRequest request, CancellationToken ct = default);
    Task<ExamSummaryDto> SubmitForApprovalAsync(Guid examId, CancellationToken ct = default);
    Task<ExamSummaryDto> ApproveExamAsync(Guid examId, CancellationToken ct = default);
    Task<ExamSummaryDto> CloseExamAsync(Guid examId, CancellationToken ct = default);
    Task GrantReattemptAsync(Guid examId, Guid studentId, CancellationToken ct = default);

    Task<StartExamResponse> StartOrResumeAttemptAsync(Guid examId, CancellationToken ct = default);
    Task SaveAnswerAsync(Guid attemptId, SaveAnswerRequest request, CancellationToken ct = default);
    Task<int> SyncAnswersAsync(Guid attemptId, SyncAnswersRequest request, CancellationToken ct = default);
    Task<LogViolationResponse> LogViolationAsync(Guid attemptId, LogViolationRequest request, CancellationToken ct = default);
    Task<AttemptSubmitResultDto> SubmitAttemptAsync(Guid attemptId, bool isAutoSubmit = false, CancellationToken ct = default);

    Task<IReadOnlyList<ExamAttemptSummaryDto>> GetAttemptsAsync(Guid examId, CancellationToken ct = default);
    Task<AttemptReviewDto> GetAttemptReviewAsync(Guid attemptId, CancellationToken ct = default);
    Task<AttemptSubmitResultDto> ManualGradeAsync(Guid attemptId, ManualGradeRequest request, CancellationToken ct = default);
    Task<ExamAnalyticsDto> GetAnalyticsAsync(Guid examId, CancellationToken ct = default);
    Task<int> AutoSubmitExpiredAttemptsAsync(CancellationToken ct = default);
}

public sealed class OnlineExamService(
    IAppDbContext db,
    IFileStorageService fileStorage,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    IRealtimeNotifier realtime,
    INotificationSender notificationSender) : IOnlineExamService
{
    private static readonly TimeSpan NetworkGrace = TimeSpan.FromSeconds(5);

    public async Task<IReadOnlyList<QuestionDto>> GetQuestionsAsync(Guid? subjectId = null, CancellationToken ct = default)
    {
        var q = db.Questions.AsNoTracking()
            .Include(x => x.Subject)
            .Include(x => x.Options)
            .AsQueryable();
        if (subjectId.HasValue) q = q.Where(x => x.SubjectId == subjectId.Value);

        var items = await q.OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        return items.Select(x => new QuestionDto(
            x.Id, x.SubjectId, x.Subject.Name, x.Type, x.Prompt, x.DefaultMarks, x.DefaultNegativeMarks, x.Difficulty, x.ImageAttachmentId,
            x.Options.OrderBy(o => o.SortOrder).Select(o => new OptionSnapshot(o.Id.ToString(), o.Text, o.IsCorrect)).ToList()))
            .ToList();
    }

    public async Task<QuestionDto> CreateQuestionAsync(CreateQuestionRequest request, Stream? image, string? fileName, string? contentType, long fileLen, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var teacher = await ResolveTeacherAsync(uid, ct);

        if (ExamGrader.IsObjective(request.Type))
        {
            if (request.Options.Count < 2)
                throw new DomainException("OPTIONS_REQUIRED", "Objective questions need at least 2 options.", 400);
            if (!request.Options.Any(o => o.IsCorrect))
                throw new DomainException("CORRECT_OPTION_REQUIRED", "Mark at least one option as correct.", 400);
        }

        Guid? imgId = null;
        if (image is not null && fileLen > 0 && !string.IsNullOrWhiteSpace(fileName))
        {
            var att = await AttachmentHelper.SaveValidatedAttachmentAsync(db, fileStorage, image, fileName, contentType ?? "image/png", fileLen, uid, ct);
            imgId = att.Id;
        }

        var q = new Question
        {
            SubjectId = request.SubjectId,
            CreatedByTeacherId = teacher.Id,
            Type = request.Type,
            Prompt = request.Prompt.Trim(),
            DefaultMarks = request.DefaultMarks <= 0 ? 1m : request.DefaultMarks,
            DefaultNegativeMarks = Math.Max(0m, request.DefaultNegativeMarks),
            Difficulty = request.Difficulty?.Trim(),
            ImageAttachmentId = imgId
        };
        var order = 1;
        foreach (var opt in request.Options)
        {
            q.Options.Add(new QuestionOption { QuestionId = q.Id, Text = opt.Text.Trim(), IsCorrect = opt.IsCorrect, SortOrder = order++ });
        }
        db.Questions.Add(q);
        await db.SaveChangesAsync(ct);

        return (await GetQuestionsAsync(q.SubjectId, ct)).First(x => x.Id == q.Id);
    }

    public async Task DeleteQuestionAsync(Guid id, CancellationToken ct = default)
    {
        var q = await db.Questions.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainException("QUESTION_NOT_FOUND", "Question not found.", 404);
        db.Questions.Remove(q);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ExamSummaryDto>> ListExamsAsync(Guid? academicYearId = null, Guid? sectionId = null, CancellationToken ct = default)
    {
        var yearId = academicYearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => y.Id).FirstAsync(ct);
        var q = db.Exams.AsNoTracking()
            .Include(e => e.ExamType)
            .Include(e => e.Section).ThenInclude(s => s.ClassRoom)
            .Include(e => e.Subject)
            .Include(e => e.Questions)
            .Include(e => e.Attempts)
            .Where(e => e.AcademicYearId == yearId);

        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
            var secList = scope.SectionIds.ToList();
            if (sectionId.HasValue)
            {
                if (!scope.CanAccessSection(sectionId.Value))
                    throw new DomainException("EXAM_SCOPE_DENIED", "You can only view exams for your assigned sections.", 403);
                q = q.Where(e => e.SectionId == sectionId.Value);
            }
            else
            {
                q = q.Where(e => e.CreatedByTeacherId == scope.TeacherId || secList.Contains(e.SectionId));
            }
        }
        else if (sectionId.HasValue)
        {
            q = q.Where(e => e.SectionId == sectionId.Value);
        }

        var items = await q.OrderByDescending(e => e.StartsAtUtc).ToListAsync(ct);
        return items.Select(e => MapExamSummary(e, null)).ToList();
    }

    public async Task<IReadOnlyList<ExamSummaryDto>> ListMyExamsAsync(CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid, ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student profile required.", 403);
        var yearId = await db.AcademicYears.Where(y => y.IsActive).Select(y => y.Id).FirstAsync(ct);
        var secId = await db.StudentEnrollments
            .Where(e => e.StudentId == student.Id && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active)
            .Select(e => (Guid?)e.SectionId).FirstOrDefaultAsync(ct);
        if (!secId.HasValue) return [];

        var items = await db.Exams.AsNoTracking()
            .Include(e => e.ExamType)
            .Include(e => e.Section).ThenInclude(s => s.ClassRoom)
            .Include(e => e.Subject)
            .Include(e => e.Questions)
            .Include(e => e.Attempts)
            .Where(e => e.AcademicYearId == yearId && e.SectionId == secId.Value && (e.Status == ExamStatus.Published || e.Status == ExamStatus.Closed))
            .OrderByDescending(e => e.StartsAtUtc)
            .ToListAsync(ct);

        return items.Select(e => MapExamSummary(e, student.Id)).ToList();
    }

    public async Task<ExamSummaryDto> CreateExamAsync(CreateExamRequest request, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var teacher = await ResolveTeacherAsync(uid, ct);
        var isAdmin = TeacherScopeHelper.IsAdmin(currentUser);
        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, request.AcademicYearId, ct);
            if (!scope.CanTeachSubjectInSection(request.SectionId, request.SubjectId))
                throw new DomainException("EXAM_SCOPE_DENIED", "You can only create exams for subjects and sections assigned to you.", 403);
        }

        var bankIds = request.Questions.Select(x => x.QuestionId).Distinct().ToList();
        var bankQuestions = await db.Questions.AsNoTracking()
            .Include(q => q.Options)
            .Where(q => bankIds.Contains(q.Id))
            .ToDictionaryAsync(q => q.Id, ct);

        if (bankQuestions.Count != bankIds.Count)
            throw new DomainException("QUESTION_NOT_FOUND", "One or more selected bank questions were not found.", 404);

        var totalMarks = request.Questions.Sum(x => x.Marks > 0 ? x.Marks : bankQuestions[x.QuestionId].DefaultMarks);
        var requireApproval = await GetBoolSettingAsync("exam.requireAdminApproval", true, ct);

        var exam = new Exam
        {
            AcademicYearId = request.AcademicYearId,
            ExamTypeId = request.ExamTypeId,
            SectionId = request.SectionId,
            SubjectId = request.SubjectId,
            CreatedByTeacherId = teacher.Id,
            Title = request.Title.Trim(),
            Instructions = request.Instructions?.Trim(),
            StartsAtUtc = EnsureUtc(request.StartsAtUtc),
            EndsAtUtc = EnsureUtc(request.EndsAtUtc),
            DurationMinutes = request.DurationMinutes,
            TotalMarks = totalMarks,
            PassingMarks = request.PassingMarks,
            NegativeMarkingEnabled = request.NegativeMarkingEnabled,
            ShuffleQuestions = request.ShuffleQuestions,
            ShuffleOptions = request.ShuffleOptions,
            MaxViolationsBeforeAutoSubmit = request.MaxViolationsBeforeAutoSubmit,
            Status = isAdmin || !requireApproval ? ExamStatus.Published : ExamStatus.PendingApproval,
            ApprovedByUserId = isAdmin ? uid : null,
            ApprovedAtUtc = isAdmin ? clock.UtcNow : null
        };
        db.Exams.Add(exam);

        var order = 1;
        foreach (var qInput in request.Questions)
        {
            var src = bankQuestions[qInput.QuestionId];
            var snapshots = src.Options.OrderBy(o => o.SortOrder)
                .Select(o => new OptionSnapshot(o.Id.ToString(), o.Text, o.IsCorrect)).ToList();

            db.ExamQuestions.Add(new ExamQuestion
            {
                ExamId = exam.Id,
                SourceQuestionId = src.Id,
                SortOrder = order++,
                Marks = qInput.Marks > 0 ? qInput.Marks : src.DefaultMarks,
                NegativeMarks = Math.Max(0m, qInput.NegativeMarks),
                TypeSnapshot = src.Type,
                PromptSnapshot = src.Prompt,
                OptionsSnapshotJson = JsonSerializer.Serialize(snapshots),
                ImageAttachmentId = src.ImageAttachmentId
            });
        }

        Audit("EXAM_CREATED", nameof(Exam), exam.Id.ToString(), new { exam.Title, exam.Status, exam.TotalMarks });
        await db.SaveChangesAsync(ct);

        return (await ListExamsAsync(exam.AcademicYearId, exam.SectionId, ct)).First(e => e.Id == exam.Id);
    }

    public async Task<ExamSummaryDto> SubmitForApprovalAsync(Guid examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct)
            ?? throw new DomainException("EXAM_NOT_FOUND", "Exam not found.", 404);
        await EnsureTeacherCanAccessExamAsync(exam, ct);
        exam.Status = ExamStatus.PendingApproval;
        await db.SaveChangesAsync(ct);
        return (await ListExamsAsync(exam.AcademicYearId, exam.SectionId, ct)).First(e => e.Id == exam.Id);
    }

    public async Task<ExamSummaryDto> ApproveExamAsync(Guid examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct)
            ?? throw new DomainException("EXAM_NOT_FOUND", "Exam not found.", 404);
        exam.Status = ExamStatus.Published;
        exam.ApprovedByUserId = currentUser.UserId;
        exam.ApprovedAtUtc = clock.UtcNow;

        Audit("EXAM_APPROVED", nameof(Exam), exam.Id.ToString(), new { exam.Title });
        await db.SaveChangesAsync(ct);
        return (await ListExamsAsync(exam.AcademicYearId, exam.SectionId, ct)).First(e => e.Id == exam.Id);
    }

    public async Task<ExamSummaryDto> CloseExamAsync(Guid examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.Id == examId, ct)
            ?? throw new DomainException("EXAM_NOT_FOUND", "Exam not found.", 404);
        await EnsureTeacherCanAccessExamAsync(exam, ct);
        exam.Status = ExamStatus.Closed;
        await db.SaveChangesAsync(ct);
        return (await ListExamsAsync(exam.AcademicYearId, exam.SectionId, ct)).First(e => e.Id == exam.Id);
    }

    public async Task GrantReattemptAsync(Guid examId, Guid studentId, CancellationToken ct = default)
    {
        var exam = await db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == examId, ct)
            ?? throw new DomainException("EXAM_NOT_FOUND", "Exam not found.", 404);
        await EnsureTeacherCanAccessExamAsync(exam, ct);
        var key = $"exam.reattempts:{examId}";
        var setting = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, ct);
        var map = setting is null
            ? new Dictionary<Guid, int>()
            : JsonSerializer.Deserialize<Dictionary<Guid, int>>(setting.ValueJson) ?? [];

        map[studentId] = map.GetValueOrDefault(studentId, 1) + 1;
        if (setting is null)
        {
            db.Settings.Add(new Setting { Key = key, Category = "EXAM", ValueJson = JsonSerializer.Serialize(map), Description = "Per-student allowed attempt counts" });
        }
        else
        {
            setting.ValueJson = JsonSerializer.Serialize(map);
        }

        Audit("EXAM_REATTEMPT_GRANTED", nameof(Exam), examId.ToString(), new { studentId, allowed = map[studentId] });
        await db.SaveChangesAsync(ct);
    }

    public async Task<StartExamResponse> StartOrResumeAttemptAsync(Guid examId, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var student = await db.Students.FirstOrDefaultAsync(s => s.UserId == uid && s.IsActive, ct)
            ?? throw new DomainException("STUDENT_REQUIRED", "Only enrolled students can take online exams.", 403);

        var exam = await db.Exams
            .Include(e => e.Questions)
            .FirstOrDefaultAsync(e => e.Id == examId, ct)
            ?? throw new DomainException("EXAM_NOT_FOUND", "Exam not found.", 404);

        if (exam.Status != ExamStatus.Published)
            throw new DomainException("EXAM_NOT_AVAILABLE", "This exam is not open for attempts.", 403);

        var enrolled = await db.StudentEnrollments.AnyAsync(e =>
            e.StudentId == student.Id && e.AcademicYearId == exam.AcademicYearId && e.SectionId == exam.SectionId && e.Status == EnrollmentStatus.Active, ct);
        if (!enrolled)
            throw new DomainException("WRONG_SECTION", "This exam is not assigned to your section.", 403);

        var now = clock.UtcNow;
        if (now < exam.StartsAtUtc)
            throw new DomainException("EXAM_NOT_STARTED", $"This exam unlocks at {exam.StartsAtUtc:yyyy-MM-dd HH:mm} UTC.", 403);
        if (now > exam.EndsAtUtc)
            throw new DomainException("EXAM_ENDED", "The exam window has ended.", 403);

        var attempts = await db.ExamAttempts
            .Include(a => a.Answers)
            .Where(a => a.ExamId == exam.Id && a.StudentId == student.Id)
            .OrderByDescending(a => a.AttemptNumber)
            .ToListAsync(ct);

        var inProgress = attempts.FirstOrDefault(a => a.Status == ExamAttemptStatus.InProgress);
        var resumed = false;

        if (inProgress is not null)
        {
            if (now > inProgress.ServerDeadlineAtUtc.Add(NetworkGrace))
            {
                await FinalizeAttemptAsync(inProgress, exam, isAutoSubmit: true, ct);
                throw new DomainException("EXAM_TIME_EXPIRED", "Your attempt time expired and was auto-submitted.", 403);
            }
            resumed = true;
        }
        else
        {
            var allowedAttempts = await GetAllowedAttemptsAsync(exam.Id, student.Id, ct);
            if (attempts.Count >= allowedAttempts)
                throw new DomainException("EXAM_ALREADY_ATTEMPTED", "You have already submitted this exam. Contact your teacher for a re-attempt.", 409);

            var durationEnd = now.AddMinutes(exam.DurationMinutes);
            var deadline = durationEnd < exam.EndsAtUtc ? durationEnd : exam.EndsAtUtc;

            inProgress = new ExamAttempt
            {
                ExamId = exam.Id,
                StudentId = student.Id,
                AttemptNumber = attempts.Count + 1,
                StartedAtUtc = now,
                ServerDeadlineAtUtc = deadline,
                ShuffleSeed = $"{exam.Id:N}:{student.Id:N}:{attempts.Count + 1}",
                Status = ExamAttemptStatus.InProgress
            };
            db.ExamAttempts.Add(inProgress);
            await db.SaveChangesAsync(ct);
        }

        var orderedQuestions = exam.ShuffleQuestions
            ? ExamGrader.DeterministicShuffle(exam.Questions.OrderBy(q => q.SortOrder).ToList(), inProgress.ShuffleSeed)
            : exam.Questions.OrderBy(q => q.SortOrder).ToList();

        var answerMap = inProgress.Answers.ToDictionary(a => a.ExamQuestionId);

        var qDtos = orderedQuestions.Select(q =>
        {
            var options = ParseOptions(q.OptionsSnapshotJson);
            if (exam.ShuffleOptions && options.Count > 1)
                options = ExamGrader.DeterministicShuffle(options, $"{inProgress.ShuffleSeed}:{q.Id:N}");

            answerMap.TryGetValue(q.Id, out var saved);
            var savedOpts = ParseSelectedIds(saved?.SelectedOptionIdsJson);

            return new StudentExamQuestionDto(
                q.Id, q.TypeSnapshot, q.PromptSnapshot, q.Marks, q.NegativeMarks, q.ImageAttachmentId,
                options.Select(o => new StudentOptionDto(o.Id, o.Text)).ToList(), // NEVER include IsCorrect!
                savedOpts, saved?.TextAnswer, saved?.MarkedForReview ?? false);
        }).ToList();

        var remaining = Math.Max(0, (int)(inProgress.ServerDeadlineAtUtc - now).TotalSeconds);
        return new StartExamResponse(
            inProgress.Id, exam.Id, exam.Title, now, inProgress.ServerDeadlineAtUtc,
            remaining, inProgress.ViolationCount, exam.MaxViolationsBeforeAutoSubmit, resumed, qDtos);
    }

    public async Task SaveAnswerAsync(Guid attemptId, SaveAnswerRequest request, CancellationToken ct = default)
    {
        var (attempt, exam) = await LoadActiveStudentAttemptAsync(attemptId, ct);
        var now = clock.UtcNow;

        if (now > attempt.ServerDeadlineAtUtc.Add(NetworkGrace))
        {
            await FinalizeAttemptAsync(attempt, exam, isAutoSubmit: true, ct);
            throw new DomainException("EXAM_TIME_EXPIRED", "Exam time has ended. Your answers have been auto-submitted.", 403);
        }

        UpsertAnswer(attempt, request, now);
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> SyncAnswersAsync(Guid attemptId, SyncAnswersRequest request, CancellationToken ct = default)
    {
        var (attempt, exam) = await LoadActiveStudentAttemptAsync(attemptId, ct);
        var now = clock.UtcNow;

        if (now > attempt.ServerDeadlineAtUtc.Add(NetworkGrace))
        {
            await FinalizeAttemptAsync(attempt, exam, isAutoSubmit: true, ct);
            throw new DomainException("EXAM_TIME_EXPIRED", "Exam time expired before offline answers synced.", 403);
        }

        foreach (var ans in request.Answers)
            UpsertAnswer(attempt, ans, now);

        await db.SaveChangesAsync(ct);
        return request.Answers.Count;
    }

    public async Task<LogViolationResponse> LogViolationAsync(Guid attemptId, LogViolationRequest request, CancellationToken ct = default)
    {
        var (attempt, exam) = await LoadActiveStudentAttemptAsync(attemptId, ct);
        var now = clock.UtcNow;

        attempt.ViolationCount++;
        db.AttemptViolations.Add(new AttemptViolation
        {
            AttemptId = attempt.Id,
            Type = request.Type,
            Details = request.Details?.Trim(),
            OccurredAtUtc = now
        });

        var autoSubmitted = false;
        if (attempt.ViolationCount >= exam.MaxViolationsBeforeAutoSubmit)
        {
            await FinalizeAttemptAsync(attempt, exam, isAutoSubmit: true, ct);
            autoSubmitted = true;
        }
        else
        {
            await db.SaveChangesAsync(ct);
        }

        await realtime.BroadcastToGroupAsync($"exam-monitor:{exam.Id}", "ExamViolation", new
        {
            examId = exam.Id,
            attemptId = attempt.Id,
            studentId = attempt.StudentId,
            violationType = request.Type.ToString(),
            violationCount = attempt.ViolationCount,
            autoSubmitted,
            occurredAtUtc = now
        }, ct);

        return new LogViolationResponse(attempt.ViolationCount, exam.MaxViolationsBeforeAutoSubmit, autoSubmitted);
    }

    public async Task<AttemptSubmitResultDto> SubmitAttemptAsync(Guid attemptId, bool isAutoSubmit = false, CancellationToken ct = default)
    {
        var (attempt, exam) = await LoadActiveStudentAttemptAsync(attemptId, ct);
        return await FinalizeAttemptAsync(attempt, exam, isAutoSubmit, ct);
    }

    public async Task<IReadOnlyList<ExamAttemptSummaryDto>> GetAttemptsAsync(Guid examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == examId, ct)
            ?? throw new DomainException("EXAM_NOT_FOUND", "Exam not found.", 404);
        await EnsureTeacherCanAccessExamAsync(exam, ct);

        return await db.ExamAttempts.AsNoTracking()
            .Include(a => a.Student)
            .Where(a => a.ExamId == examId)
            .OrderByDescending(a => a.StartedAtUtc)
            .Select(a => new ExamAttemptSummaryDto(
                a.Id, a.StudentId, a.Student.FullName, a.Student.AdmissionNumber,
                a.AttemptNumber, a.Status, a.StartedAtUtc, a.ServerDeadlineAtUtc, a.SubmittedAtUtc,
                a.ViolationCount, a.AutoScore, a.ManualScore, a.FinalScore))
            .ToListAsync(ct);
    }

    public async Task<AttemptReviewDto> GetAttemptReviewAsync(Guid attemptId, CancellationToken ct = default)
    {
        var attempt = await db.ExamAttempts.AsNoTracking()
            .Include(a => a.Student)
            .Include(a => a.Exam).ThenInclude(e => e.Questions)
            .Include(a => a.Answers)
            .Include(a => a.Violations)
            .FirstOrDefaultAsync(a => a.Id == attemptId, ct)
            ?? throw new DomainException("ATTEMPT_NOT_FOUND", "Attempt not found.", 404);

        await EnsureTeacherCanAccessExamAsync(attempt.Exam, ct);

        var summary = new ExamAttemptSummaryDto(
            attempt.Id, attempt.StudentId, attempt.Student.FullName, attempt.Student.AdmissionNumber,
            attempt.AttemptNumber, attempt.Status, attempt.StartedAtUtc, attempt.ServerDeadlineAtUtc, attempt.SubmittedAtUtc,
            attempt.ViolationCount, attempt.AutoScore, attempt.ManualScore, attempt.FinalScore);

        var answers = attempt.Exam.Questions.OrderBy(q => q.SortOrder).Select(q =>
        {
            var ans = attempt.Answers.FirstOrDefault(a => a.ExamQuestionId == q.Id);
            return new AttemptAnswerReviewDto(
                q.Id, q.TypeSnapshot, q.PromptSnapshot, q.Marks,
                ParseOptions(q.OptionsSnapshotJson),
                ParseSelectedIds(ans?.SelectedOptionIdsJson),
                ans?.TextAnswer, ans?.AwardedMarks, ans?.TeacherComment);
        }).ToList();

        var violations = attempt.Violations.OrderBy(v => v.OccurredAtUtc)
            .Select(v => new AttemptViolationDto(v.Type, v.Details, v.OccurredAtUtc)).ToList();

        return new AttemptReviewDto(summary, answers, violations);
    }

    public async Task<AttemptSubmitResultDto> ManualGradeAsync(Guid attemptId, ManualGradeRequest request, CancellationToken ct = default)
    {
        var attempt = await db.ExamAttempts
            .Include(a => a.Exam).ThenInclude(e => e.Questions)
            .Include(a => a.Answers)
            .FirstOrDefaultAsync(a => a.Id == attemptId, ct)
            ?? throw new DomainException("ATTEMPT_NOT_FOUND", "Attempt not found.", 404);

        await EnsureTeacherCanAccessExamAsync(attempt.Exam, ct);

        var qMap = attempt.Exam.Questions.ToDictionary(q => q.Id);
        foreach (var item in request.Grades)
        {
            if (!qMap.TryGetValue(item.ExamQuestionId, out var q)) continue;
            if (item.AwardedMarks < 0 || item.AwardedMarks > q.Marks)
                throw new DomainException("INVALID_MARKS", $"Marks for question must be between 0 and {q.Marks}.", 400);

            var ans = attempt.Answers.FirstOrDefault(a => a.ExamQuestionId == item.ExamQuestionId);
            if (ans is null)
            {
                ans = new AttemptAnswer { AttemptId = attempt.Id, ExamQuestionId = item.ExamQuestionId, SavedAtUtc = clock.UtcNow };
                db.AttemptAnswers.Add(ans);
            }
            ans.AwardedMarks = item.AwardedMarks;
            ans.TeacherComment = item.TeacherComment?.Trim();
        }

        var manualSum = attempt.Answers
            .DistinctBy(a => a.ExamQuestionId)
            .Where(a => qMap.TryGetValue(a.ExamQuestionId, out var q) && !ExamGrader.IsObjective(q.TypeSnapshot))
            .Sum(a => a.AwardedMarks ?? 0m);

        attempt.ManualScore = manualSum;
        attempt.FinalScore = Math.Max(0m, (attempt.AutoScore ?? 0m) + manualSum);
        attempt.Status = ExamAttemptStatus.Graded;

        await PublishScoreToMarksAsync(attempt, attempt.Exam, ct);
        await db.SaveChangesAsync(ct);

        return new AttemptSubmitResultDto(attempt.Id, attempt.Status, attempt.AutoScore ?? 0m, attempt.ManualScore, attempt.FinalScore, attempt.Exam.TotalMarks, false);
    }

    public async Task<ExamAnalyticsDto> GetAnalyticsAsync(Guid examId, CancellationToken ct = default)
    {
        var exam = await db.Exams.AsNoTracking()
            .Include(e => e.Questions)
            .Include(e => e.Attempts).ThenInclude(a => a.Answers)
            .FirstOrDefaultAsync(e => e.Id == examId, ct)
            ?? throw new DomainException("EXAM_NOT_FOUND", "Exam not found.", 404);

        await EnsureTeacherCanAccessExamAsync(exam, ct);

        var graded = exam.Attempts.Where(a => a.FinalScore.HasValue).ToList();
        var avg = graded.Count == 0 ? 0m : Math.Round(graded.Average(a => a.FinalScore!.Value), 2);
        var high = graded.Count == 0 ? 0m : graded.Max(a => a.FinalScore!.Value);
        var low = graded.Count == 0 ? 0m : graded.Min(a => a.FinalScore!.Value);
        var passPct = graded.Count == 0 ? 0m : Math.Round(graded.Count(a => a.FinalScore!.Value >= exam.PassingMarks) * 100m / graded.Count, 1);

        var qStats = exam.Questions.OrderBy(q => q.SortOrder).Select(q =>
        {
            var answers = exam.Attempts.SelectMany(a => a.Answers).Where(a => a.ExamQuestionId == q.Id).ToList();
            var correct = answers.Count(a => a.AwardedMarks.HasValue && a.AwardedMarks.Value >= q.Marks);
            var pct = answers.Count == 0 ? 0m : Math.Round(correct * 100m / answers.Count, 1);
            return new QuestionAccuracyDto(q.Id, q.PromptSnapshot, q.TypeSnapshot, answers.Count, correct, pct);
        }).ToList();

        return new ExamAnalyticsDto(exam.Id, exam.Title, exam.Attempts.Count, graded.Count, avg, high, low, passPct, qStats);
    }

    public async Task<int> AutoSubmitExpiredAttemptsAsync(CancellationToken ct = default)
    {
        var cutoff = clock.UtcNow.Subtract(NetworkGrace);
        var expired = await db.ExamAttempts
            .Include(a => a.Exam).ThenInclude(e => e.Questions)
            .Include(a => a.Answers)
            .Where(a => a.Status == ExamAttemptStatus.InProgress && a.ServerDeadlineAtUtc < cutoff)
            .ToListAsync(ct);

        foreach (var attempt in expired)
            await FinalizeAttemptAsync(attempt, attempt.Exam, isAutoSubmit: true, ct);

        return expired.Count;
    }

    private async Task<AttemptSubmitResultDto> FinalizeAttemptAsync(ExamAttempt attempt, Exam exam, bool isAutoSubmit, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var hasSubjective = exam.Questions.Any(q => !ExamGrader.IsObjective(q.TypeSnapshot));
        var autoScore = 0m;

        foreach (var q in exam.Questions.Where(q => ExamGrader.IsObjective(q.TypeSnapshot)))
        {
            var ans = attempt.Answers.FirstOrDefault(a => a.ExamQuestionId == q.Id);
            var selected = ParseSelectedIds(ans?.SelectedOptionIdsJson);
            var options = ParseOptions(q.OptionsSnapshotJson);
            var scored = ExamGrader.ScoreAnswer(q.TypeSnapshot, q.Marks, q.NegativeMarks, exam.NegativeMarkingEnabled, options, selected) ?? 0m;
            autoScore += scored;

            if (ans is not null)
                ans.AwardedMarks = scored;
        }

        autoScore = Math.Max(0m, autoScore);
        attempt.SubmittedAtUtc = now;
        attempt.AutoScore = autoScore;

        if (!hasSubjective)
        {
            attempt.ManualScore = 0m;
            attempt.FinalScore = autoScore;
            attempt.Status = ExamAttemptStatus.Graded;
            await PublishScoreToMarksAsync(attempt, exam, ct);
        }
        else
        {
            attempt.Status = isAutoSubmit ? ExamAttemptStatus.AutoSubmitted : ExamAttemptStatus.Submitted;
        }

        var studentUserId = await db.Students.Where(s => s.Id == attempt.StudentId).Select(s => s.UserId).FirstOrDefaultAsync(ct);
        if (studentUserId != Guid.Empty)
        {
            await notificationSender.SendAsync(studentUserId, NotificationChannel.Push,
                $"Exam Submitted: {exam.Title}",
                hasSubjective ? "Submitted! Final score will appear after teacher evaluation." : $"Instant score: {attempt.FinalScore}/{exam.TotalMarks}.",
                ct: ct);
        }

        await db.SaveChangesAsync(ct);

        return new AttemptSubmitResultDto(attempt.Id, attempt.Status, autoScore, attempt.ManualScore, attempt.FinalScore, exam.TotalMarks, hasSubjective);
    }

    private async Task PublishScoreToMarksAsync(ExamAttempt attempt, Exam exam, CancellationToken ct)
    {
        if (!attempt.FinalScore.HasValue) return;
        var scale = await db.GradeScales.AsNoTracking().Include(g => g.Bands).FirstOrDefaultAsync(g => g.IsDefault, ct);
        var bands = scale?.Bands.Select(b => new GradeBandDto(b.Id, b.Code, b.MinPercent, b.MaxPercent, b.Remark, b.IsPassing)).ToList() ?? [];
        var pct = GradeCalculator.ComputePercentage(attempt.FinalScore.Value, exam.TotalMarks);
        var grade = GradeCalculator.MatchBand(pct, bands).Code;

        var existing = await db.MarkEntries.FirstOrDefaultAsync(m =>
            m.AcademicYearId == exam.AcademicYearId &&
            m.ExamTypeId == exam.ExamTypeId &&
            m.StudentId == attempt.StudentId &&
            m.SubjectId == exam.SubjectId, ct);

        if (existing is null)
        {
            db.MarkEntries.Add(new MarkEntry
            {
                AcademicYearId = exam.AcademicYearId,
                ExamTypeId = exam.ExamTypeId,
                StudentId = attempt.StudentId,
                SubjectId = exam.SubjectId,
                SourceExamAttemptId = attempt.Id,
                MarksObtained = attempt.FinalScore.Value,
                MaxMarks = exam.TotalMarks,
                GradeCode = grade,
                IsAbsent = false,
                Remarks = $"Online Exam: {exam.Title}",
                EnteredByUserId = currentUser.UserId ?? attempt.Exam.ApprovedByUserId ?? await db.Users.Select(u => u.Id).FirstAsync(ct)
            });
        }
        else
        {
            existing.SourceExamAttemptId = attempt.Id;
            existing.MarksObtained = attempt.FinalScore.Value;
            existing.MaxMarks = exam.TotalMarks;
            existing.GradeCode = grade;
            existing.IsAbsent = false;
            existing.Remarks = $"Online Exam: {exam.Title}";
        }
    }

    private async Task<(ExamAttempt Attempt, Exam Exam)> LoadActiveStudentAttemptAsync(Guid attemptId, CancellationToken ct)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var attempt = await db.ExamAttempts
            .Include(a => a.Student)
            .Include(a => a.Exam).ThenInclude(e => e.Questions)
            .Include(a => a.Answers)
            .FirstOrDefaultAsync(a => a.Id == attemptId, ct)
            ?? throw new DomainException("ATTEMPT_NOT_FOUND", "Exam attempt not found.", 404);

        if (attempt.Student.UserId != uid)
            throw new DomainException("ATTEMPT_FORBIDDEN", "You can only modify your own exam attempt.", 403);

        if (attempt.Status != ExamAttemptStatus.InProgress)
            throw new DomainException("ATTEMPT_ALREADY_CLOSED", "This exam attempt has already been submitted.", 409);

        return (attempt, attempt.Exam);
    }

    private void UpsertAnswer(ExamAttempt attempt, SaveAnswerRequest req, DateTime now)
    {
        var ans = attempt.Answers.FirstOrDefault(a => a.ExamQuestionId == req.ExamQuestionId);
        var optsJson = JsonSerializer.Serialize(req.SelectedOptionIds ?? []);
        if (ans is null)
        {
            ans = new AttemptAnswer
            {
                AttemptId = attempt.Id,
                ExamQuestionId = req.ExamQuestionId,
                SelectedOptionIdsJson = optsJson,
                TextAnswer = req.TextAnswer,
                MarkedForReview = req.MarkedForReview,
                SavedAtUtc = now
            };
            db.AttemptAnswers.Add(ans);
        }
        else
        {
            ans.SelectedOptionIdsJson = optsJson;
            ans.TextAnswer = req.TextAnswer;
            ans.MarkedForReview = req.MarkedForReview;
            ans.SavedAtUtc = now;
        }
    }

    private async Task<int> GetAllowedAttemptsAsync(Guid examId, Guid studentId, CancellationToken ct)
    {
        var raw = await db.Settings.Where(s => s.Key == $"exam.reattempts:{examId}").Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(raw)) return 1;
        var map = JsonSerializer.Deserialize<Dictionary<Guid, int>>(raw);
        return map is not null && map.TryGetValue(studentId, out var allowed) ? allowed : 1;
    }

    private async Task EnsureTeacherCanAccessExamAsync(Exam exam, CancellationToken ct)
    {
        if (!TeacherScopeHelper.IsScopedTeacher(currentUser)) return;
        var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, exam.AcademicYearId, ct);
        if (exam.CreatedByTeacherId != scope.TeacherId && !scope.CanAccessSection(exam.SectionId))
            throw new DomainException("EXAM_SCOPE_DENIED", "You can only manage exams for your assigned sections.", 403);
    }

    private async Task<Domain.Entities.Academic.Teacher> ResolveTeacherAsync(Guid userId, CancellationToken ct)
    {
        var t = await db.Teachers.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (t is not null) return t;
        if (currentUser.IsInRole(RoleCodes.Admin) || currentUser.IsInRole(RoleCodes.SuperAdmin))
            return await db.Teachers.FirstAsync(ct);
        throw new DomainException("TEACHER_REQUIRED", "Only teachers or admins can perform this action.", 403);
    }

    private async Task<bool> GetBoolSettingAsync(string key, bool fallback, CancellationToken ct)
    {
        var raw = await db.Settings.Where(s => s.Key == key).Select(s => s.ValueJson).FirstOrDefaultAsync(ct);
        return raw is not null && bool.TryParse(raw.Trim('"'), out var v) ? v : fallback;
    }

    private static ExamSummaryDto MapExamSummary(Exam e, Guid? studentId)
    {
        var mine = studentId.HasValue
            ? e.Attempts.Where(a => a.StudentId == studentId.Value).OrderByDescending(a => a.AttemptNumber).FirstOrDefault()
            : null;
        return new ExamSummaryDto(
            e.Id, e.AcademicYearId, e.ExamTypeId, e.ExamType.Name,
            e.SectionId, e.Section.ClassRoom.Name, e.Section.Name,
            e.SubjectId, e.Subject.Name,
            e.Title, e.Instructions, e.StartsAtUtc, e.EndsAtUtc, e.DurationMinutes,
            e.TotalMarks, e.PassingMarks, e.NegativeMarkingEnabled,
            e.Questions.Count, e.Attempts.Count, e.MaxViolationsBeforeAutoSubmit,
            e.Status, mine?.Status.ToString(), mine?.FinalScore);
    }

    private static List<OptionSnapshot> ParseOptions(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<OptionSnapshot>>(json) ?? []; }
        catch { return []; }
    }

    private static List<string> ParseSelectedIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? []; }
        catch { return []; }
    }

    private static DateTime EnsureUtc(DateTime dt) =>
        dt.Kind == DateTimeKind.Utc ? dt : DateTime.SpecifyKind(dt, DateTimeKind.Utc);

    private void Audit(string action, string entityType, string entityId, object data) =>
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = currentUser.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            NewValuesJson = JsonSerializer.Serialize(data),
            IpAddress = currentUser.IpAddress,
            CorrelationId = currentUser.CorrelationId,
            OccurredAtUtc = clock.UtcNow
        });
}
