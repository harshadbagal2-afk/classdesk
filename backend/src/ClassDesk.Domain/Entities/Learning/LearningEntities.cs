using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Enums;

namespace ClassDesk.Domain.Entities.Learning;

public class Assignment : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public Guid SectionId { get; set; }
    public Section Section { get; set; } = null!;

    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;

    public Guid TeacherId { get; set; }
    public Teacher Teacher { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTime DueAtUtc { get; set; }
    public decimal? MaxMarks { get; set; }

    public Guid? AttachmentId { get; set; }
    public Attachment? Attachment { get; set; }

    public ICollection<Submission> Submissions { get; set; } = new List<Submission>();
}

public class Submission : BaseEntity
{
    public Guid AssignmentId { get; set; }
    public Assignment Assignment { get; set; } = null!;

    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public string? AnswerText { get; set; }

    public Guid? AttachmentId { get; set; }
    public Attachment? Attachment { get; set; }

    public DateTime SubmittedAtUtc { get; set; }
    public SubmissionStatus Status { get; set; } = SubmissionStatus.Submitted;
    public decimal? MarksObtained { get; set; }
    public string? Feedback { get; set; }
    public DateTime? GradedAtUtc { get; set; }
}

public class ExamType : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public string Name { get; set; } = string.Empty; // Unit Test, Mid-Term, Final, Practical
    public decimal WeightagePercent { get; set; }
    public int SortOrder { get; set; }
}

public class Question : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;

    public Guid CreatedByTeacherId { get; set; }
    public Teacher CreatedByTeacher { get; set; } = null!;

    public QuestionType Type { get; set; }
    public string Prompt { get; set; } = string.Empty;
    public decimal DefaultMarks { get; set; } = 1m;
    public decimal DefaultNegativeMarks { get; set; }
    public string? Difficulty { get; set; }

    public Guid? ImageAttachmentId { get; set; }
    public Attachment? ImageAttachment { get; set; }

    public ICollection<QuestionOption> Options { get; set; } = new List<QuestionOption>();
}

public class QuestionOption : BaseEntity
{
    public Guid QuestionId { get; set; }
    public Question Question { get; set; } = null!;

    public string Text { get; set; } = string.Empty;
    public bool IsCorrect { get; set; }
    public int SortOrder { get; set; }
}

public class Exam : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public Guid ExamTypeId { get; set; }
    public ExamType ExamType { get; set; } = null!;

    public Guid SectionId { get; set; }
    public Section Section { get; set; } = null!;

    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;

    public Guid CreatedByTeacherId { get; set; }
    public Teacher CreatedByTeacher { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public string? Instructions { get; set; }
    public DateTime StartsAtUtc { get; set; }
    public DateTime EndsAtUtc { get; set; }
    public int DurationMinutes { get; set; }
    public decimal TotalMarks { get; set; }
    public decimal PassingMarks { get; set; }
    public bool NegativeMarkingEnabled { get; set; }
    public bool ShuffleQuestions { get; set; } = true;
    public bool ShuffleOptions { get; set; } = true;
    public int MaxViolationsBeforeAutoSubmit { get; set; } = 3;
    public ExamStatus Status { get; set; } = ExamStatus.Draft;

    public Guid? ApprovedByUserId { get; set; }
    public User? ApprovedByUser { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }

    public ICollection<ExamQuestion> Questions { get; set; } = new List<ExamQuestion>();
    public ICollection<ExamAttempt> Attempts { get; set; } = new List<ExamAttempt>();
}

/// <summary>Links Question Bank item to Exam with immutable snapshot fields for grading safety.</summary>
public class ExamQuestion : BaseEntity
{
    public Guid ExamId { get; set; }
    public Exam Exam { get; set; } = null!;

    public Guid? SourceQuestionId { get; set; }
    public Question? SourceQuestion { get; set; }

    public int SortOrder { get; set; }
    public decimal Marks { get; set; }
    public decimal NegativeMarks { get; set; }
    public QuestionType TypeSnapshot { get; set; }
    public string PromptSnapshot { get; set; } = string.Empty;
    public string? OptionsSnapshotJson { get; set; }
    public Guid? ImageAttachmentId { get; set; }
}

public class ExamAttempt : BaseEntity
{
    public Guid ExamId { get; set; }
    public Exam Exam { get; set; } = null!;

    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public int AttemptNumber { get; set; } = 1;
    public DateTime StartedAtUtc { get; set; }
    public DateTime ServerDeadlineAtUtc { get; set; }
    public DateTime? SubmittedAtUtc { get; set; }
    public string ShuffleSeed { get; set; } = string.Empty;
    public int ViolationCount { get; set; }
    public ExamAttemptStatus Status { get; set; } = ExamAttemptStatus.InProgress;
    public decimal? AutoScore { get; set; }
    public decimal? ManualScore { get; set; }
    public decimal? FinalScore { get; set; }

    public ICollection<AttemptAnswer> Answers { get; set; } = new List<AttemptAnswer>();
    public ICollection<AttemptViolation> Violations { get; set; } = new List<AttemptViolation>();
}

public class AttemptAnswer : BaseEntity
{
    public Guid AttemptId { get; set; }
    public ExamAttempt Attempt { get; set; } = null!;

    public Guid ExamQuestionId { get; set; }
    public ExamQuestion ExamQuestion { get; set; } = null!;

    public string? SelectedOptionIdsJson { get; set; }
    public string? TextAnswer { get; set; }
    public bool MarkedForReview { get; set; }
    public decimal? AwardedMarks { get; set; }
    public string? TeacherComment { get; set; }
    public DateTime SavedAtUtc { get; set; }
}

public class AttemptViolation : BaseEntity
{
    public Guid AttemptId { get; set; }
    public ExamAttempt Attempt { get; set; } = null!;

    public ViolationType Type { get; set; }
    public string? Details { get; set; }
    public DateTime OccurredAtUtc { get; set; }
}

public class GradeScale : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty; // e.g. Default K-12 Scale
    public bool IsDefault { get; set; }

    public ICollection<GradeBand> Bands { get; set; } = new List<GradeBand>();
}

public class GradeBand : BaseEntity
{
    public Guid GradeScaleId { get; set; }
    public GradeScale GradeScale { get; set; } = null!;

    public string Code { get; set; } = string.Empty; // A+, A, B+...
    public decimal MinPercent { get; set; }
    public decimal MaxPercent { get; set; }
    public string? Remark { get; set; }
    public bool IsPassing { get; set; } = true;
}

public class MarkEntry : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public Guid ExamTypeId { get; set; }
    public ExamType ExamType { get; set; } = null!;

    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;

    public Guid? SourceExamAttemptId { get; set; }
    public ExamAttempt? SourceExamAttempt { get; set; }

    public decimal MarksObtained { get; set; }
    public decimal MaxMarks { get; set; }
    public string? GradeCode { get; set; }
    public bool IsAbsent { get; set; }
    public string? Remarks { get; set; }

    public Guid EnteredByUserId { get; set; }
    public User EnteredByUser { get; set; } = null!;
}
