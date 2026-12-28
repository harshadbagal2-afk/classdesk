namespace ClassDesk.Domain.Enums;

public static class RoleCodes
{
    public const string SuperAdmin = "SUPER_ADMIN";
    public const string Admin = "ADMIN";
    public const string Accountant = "ACCOUNTANT";
    public const string Teacher = "TEACHER";
    public const string Student = "STUDENT";
    public const string Parent = "PARENT";

    public static readonly string[] All = [SuperAdmin, Admin, Accountant, Teacher, Student, Parent];
}

/// <summary>
/// What kind of institute a tenant is. Drives the wording the apps use
/// (School: class / section / teacher — Coaching: course / batch / faculty). Behaviour is identical.
/// </summary>
public enum InstituteType
{
    School,
    Coaching
}

public enum Gender
{
    Male,
    Female,
    Other,
    Unspecified
}

public enum EnrollmentStatus
{
    Active,
    Promoted,
    Detained,
    Transferred,
    Graduated
}

public enum AttendanceMode
{
    Daily,
    PeriodWise,
    Both
}

public enum AttendanceStatus
{
    Present,
    Absent,
    Late,
    Leave
}

public enum LeaveRequestStatus
{
    Pending,
    Approved,
    Rejected,
    Cancelled
}

public enum SubmissionStatus
{
    Submitted,
    Late,
    Graded
}

public enum QuestionType
{
    SingleChoice,
    MultipleChoice,
    TrueFalse,
    ShortAnswer,
    LongAnswer
}

public enum ExamStatus
{
    Draft,
    PendingApproval,
    Published,
    Closed
}

public enum ExamAttemptStatus
{
    InProgress,
    Submitted,
    AutoSubmitted,
    Graded
}

public enum ViolationType
{
    AppBackground,
    Screenshot,
    ScreenRecording,
    FocusLost
}

public enum NoticeTargetType
{
    All,
    Role,
    Class,
    Section,
    Student
}

public enum CalendarEventType
{
    Holiday,
    Exam,
    Event
}

public enum StudyMaterialType
{
    Pdf,
    Note,
    VideoLink,
    /// <summary>Uploaded video file (mp4/m4v/webm/mov), played inside the app.</summary>
    Video,
    /// <summary>Any other uploaded file (Word, PowerPoint, Excel, images, zip…).</summary>
    Document
}

public enum FeeFrequency
{
    Monthly,
    Quarterly,
    Yearly,
    Custom
}

public enum DiscountKind
{
    Scholarship,
    Sibling,
    Concession
}

public enum DiscountValueType
{
    Fixed,
    Percent
}

public enum ApprovalStatus
{
    Pending,
    Approved,
    Rejected
}

public enum InvoiceStatus
{
    Unpaid,
    Partial,
    Paid,
    Overdue,
    Cancelled
}

public enum InvoiceItemType
{
    Fee,
    LateFine,
    Adjustment
}

public enum PaymentMode
{
    Razorpay,
    Cash,
    Cheque,
    BankTransfer,
    Upi
}

public enum PaymentStatus
{
    Pending,
    Succeeded,
    Failed,
    Reversed
}

public enum RefundStatus
{
    PendingApproval,
    Approved,
    Processing,
    Processed,
    Rejected,
    Failed
}

public enum WebhookEventStatus
{
    Received,
    Processed,
    Failed
}

public enum NotificationChannel
{
    Push,
    Email,
    Sms
}

public enum NotificationStatus
{
    Queued,
    Sent,
    Failed
}

public enum SubstitutionStatus
{
    Pending,
    Assigned,
    Cancelled
}

/// <summary>What a live video call inside ClassDesk is for.</summary>
public enum LiveSessionKind
{
    /// <summary>A teacher (or admin) and the parents of one student.</summary>
    ParentMeeting,
    /// <summary>A teacher and the students of one section.</summary>
    OnlineClass
}

public enum LiveSessionStatus
{
    /// <summary>Booked; the host hasn't started it yet.</summary>
    Scheduled,
    /// <summary>Started by the host; invited people can join.</summary>
    Live,
    Ended,
    Cancelled
}
