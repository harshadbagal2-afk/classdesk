using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.Finance;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Entities.Learning;
using ClassDesk.Domain.Entities.Live;
using ClassDesk.Domain.Entities.Operations;
using ClassDesk.Domain.Entities.Platform;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Common.Interfaces;

public interface IAppDbContext
{
    // Platform
    DbSet<Tenant> Tenants { get; }

    // Identity
    DbSet<User> Users { get; }
    DbSet<Role> Roles { get; }
    DbSet<UserRole> UserRoles { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<PasswordResetToken> PasswordResetTokens { get; }
    DbSet<DeviceToken> DeviceTokens { get; }

    // Academic
    DbSet<AcademicYear> AcademicYears { get; }
    DbSet<ClassRoom> ClassRooms { get; }
    DbSet<Section> Sections { get; }
    DbSet<Subject> Subjects { get; }
    DbSet<ClassSubject> ClassSubjects { get; }
    DbSet<Teacher> Teachers { get; }
    DbSet<Student> Students { get; }
    DbSet<StudentEnrollment> StudentEnrollments { get; }
    DbSet<Parent> Parents { get; }
    DbSet<ParentStudent> ParentStudents { get; }
    DbSet<TeacherSubjectAssignment> TeacherSubjectAssignments { get; }

    // Operations
    DbSet<TimetableSlot> TimetableSlots { get; }
    DbSet<TimetableSubstitution> TimetableSubstitutions { get; }
    DbSet<AttendanceSession> AttendanceSessions { get; }
    DbSet<AttendanceRecord> AttendanceRecords { get; }
    DbSet<LeaveRequest> LeaveRequests { get; }

    // Learning
    DbSet<Assignment> Assignments { get; }
    DbSet<Submission> Submissions { get; }
    DbSet<ExamType> ExamTypes { get; }
    DbSet<Question> Questions { get; }
    DbSet<QuestionOption> QuestionOptions { get; }
    DbSet<Exam> Exams { get; }
    DbSet<ExamQuestion> ExamQuestions { get; }
    DbSet<ExamAttempt> ExamAttempts { get; }
    DbSet<AttemptAnswer> AttemptAnswers { get; }
    DbSet<AttemptViolation> AttemptViolations { get; }
    DbSet<GradeScale> GradeScales { get; }
    DbSet<GradeBand> GradeBands { get; }
    DbSet<MarkEntry> MarkEntries { get; }

    // Communication
    DbSet<Attachment> Attachments { get; }
    DbSet<Notice> Notices { get; }
    DbSet<NoticeTarget> NoticeTargets { get; }
    DbSet<NoticeRead> NoticeReads { get; }
    DbSet<CalendarEvent> CalendarEvents { get; }
    DbSet<StudyMaterial> StudyMaterials { get; }

    // Live video (parent–teacher meetings, online classes)
    DbSet<LiveSession> LiveSessions { get; }
    DbSet<LiveSessionParticipant> LiveSessionParticipants { get; }

    // Finance
    DbSet<FeeHead> FeeHeads { get; }
    DbSet<FeeStructure> FeeStructures { get; }
    DbSet<FeeInstalment> FeeInstalments { get; }
    DbSet<Discount> Discounts { get; }
    DbSet<Invoice> Invoices { get; }
    DbSet<InvoiceItem> InvoiceItems { get; }
    DbSet<Payment> Payments { get; }
    DbSet<PaymentAllocation> PaymentAllocations { get; }
    DbSet<Receipt> Receipts { get; }
    DbSet<Refund> Refunds { get; }
    DbSet<WebhookEvent> WebhookEvents { get; }

    // System
    DbSet<NotificationTemplate> NotificationTemplates { get; }
    DbSet<NotificationLog> NotificationLogs { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<Setting> Settings { get; }
    DbSet<NumberSequence> NumberSequences { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid? UserId { get; }
    string? Email { get; }
    IReadOnlyCollection<string> Roles { get; }
    bool MustChangePassword { get; }
    string? IpAddress { get; }
    string? CorrelationId { get; }
    bool IsInRole(string roleCode);
}

public interface ICurrentTenant
{
    Guid? TenantId { get; }
    bool IsBypassed { get; }
    IDisposable BeginScope(Guid? tenantId, bool bypass = false);
}

public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
}

public interface IPasswordHasher
{
    string Hash(string plainPassword);
    bool Verify(string plainPassword, string hash);
    bool NeedsRehash(string hash) => false;
}

public sealed record AccessTokenResult(string Token, DateTime ExpiresAtUtc);

public interface ITokenService
{
    int RefreshTokenExpiryDays { get; }
    AccessTokenResult CreateAccessToken(User user, IReadOnlyCollection<string> roleCodes);
    string GenerateSecureToken();
    string HashToken(string rawToken);
}

public interface IFileStorageService
{
    Task<string> SaveAsync(Stream content, string fileName, string contentType, CancellationToken ct = default);
    Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default);
    Task DeleteAsync(string storageKey, CancellationToken ct = default);
}

/// <summary>
/// Short-lived signed links for media files. Video players (HTML &lt;video&gt;, Android/iOS players)
/// and PDF viewers can't send the Bearer token, so after the normal permission check the API hands
/// out a link that works on its own until it expires.
/// </summary>
public interface IMediaUrlSigner
{
    /// <summary>Path relative to /api/v1, e.g. <c>/media/{id}?exp=…&amp;mode=i&amp;sig=…</c>.</summary>
    string CreatePath(Guid attachmentId, bool download, DateTime expiresAtUtc);

    /// <summary>True when the signature matches and the link hasn't expired.</summary>
    bool IsValid(Guid attachmentId, string? mode, long exp, string? sig, DateTime nowUtc);
}

public sealed record PaymentOrderRequest(long AmountMinor, string CurrencyCode, string ReceiptReference, IDictionary<string, string>? Notes = null);
public sealed record PaymentOrderResult(string GatewayOrderId, string KeyId, long AmountMinor, string CurrencyCode);
public sealed record PaymentVerificationRequest(string GatewayOrderId, string GatewayPaymentId, string Signature);

public interface IPaymentGatewayService
{
    string ProviderName { get; }
    Task<PaymentOrderResult> CreateOrderAsync(PaymentOrderRequest request, CancellationToken ct = default);
    bool VerifyPaymentSignature(PaymentVerificationRequest request);
    bool VerifyWebhookSignature(string rawPayload, string signatureHeader);
}

public interface INotificationSender
{
    Task SendAsync(Guid userId, NotificationChannel channel, string title, string body, string? dedupKey = null, CancellationToken ct = default);
}
