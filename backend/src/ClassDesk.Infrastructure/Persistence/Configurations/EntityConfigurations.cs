using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.Finance;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Entities.Learning;
using ClassDesk.Domain.Entities.Live;
using ClassDesk.Domain.Entities.Operations;
using ClassDesk.Domain.Entities.Platform;
using ClassDesk.Domain.Entities.System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClassDesk.Infrastructure.Persistence.Configurations;

internal static class IndexExtensions
{
    public static void ConfigureIdentityIndexes(this ModelBuilder mb) { }
}

public sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.Property(x => x.Code).HasMaxLength(40).IsRequired();
        b.Property(x => x.Name).HasMaxLength(160).IsRequired();
        b.Property(x => x.InstituteType).HasDefaultValue(Domain.Enums.InstituteType.School);
        b.Property(x => x.City).HasMaxLength(100);
        b.Property(x => x.State).HasMaxLength(100);
        b.Property(x => x.Address).HasMaxLength(400);
        b.Property(x => x.ContactEmail).HasMaxLength(200);
        b.Property(x => x.ContactPhone).HasMaxLength(30);
        b.Property(x => x.PlanName).HasMaxLength(40).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(500);
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.Email).HasMaxLength(200);
        b.Property(x => x.Phone).HasMaxLength(25);
        b.Property(x => x.PasswordHash).HasMaxLength(255).IsRequired();
        b.Property(x => x.PreferredLanguage).HasMaxLength(10).HasDefaultValue("en");
        b.HasIndex(x => x.Email).IsUnique();
        b.HasIndex(x => x.Phone).IsUnique();
        b.HasIndex(x => x.TenantId);
        b.HasOne(x => x.Tenant).WithMany().HasForeignKey(x => x.TenantId).IsRequired(false);
    }
}

public sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> b)
    {
        b.Property(x => x.Code).HasMaxLength(40).IsRequired();
        b.Property(x => x.Name).HasMaxLength(80).IsRequired();
        b.Property(x => x.Description).HasMaxLength(250);
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> b)
    {
        b.HasKey(x => new { x.UserId, x.RoleId });
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
        b.Property(x => x.DeviceInfo).HasMaxLength(250);
        b.Property(x => x.IpAddress).HasMaxLength(64);
        b.Property(x => x.RevokedReason).HasMaxLength(100);
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => new { x.UserId, x.RevokedAtUtc });
    }
}

public sealed class PasswordResetTokenConfiguration : IEntityTypeConfiguration<PasswordResetToken>
{
    public void Configure(EntityTypeBuilder<PasswordResetToken> b)
    {
        b.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
    }
}

public sealed class DeviceTokenConfiguration : IEntityTypeConfiguration<DeviceToken>
{
    public void Configure(EntityTypeBuilder<DeviceToken> b)
    {
        b.Property(x => x.Token).HasMaxLength(512).IsRequired();
        b.Property(x => x.Platform).HasMaxLength(20).IsRequired();
        b.HasIndex(x => x.Token).IsUnique();
    }
}

public sealed class AcademicYearConfiguration : IEntityTypeConfiguration<AcademicYear>
{
    public void Configure(EntityTypeBuilder<AcademicYear> b)
    {
        b.Property(x => x.Name).HasMaxLength(30).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
    }
}

public sealed class ClassRoomConfiguration : IEntityTypeConfiguration<ClassRoom>
{
    public void Configure(EntityTypeBuilder<ClassRoom> b)
    {
        b.Property(x => x.Name).HasMaxLength(80).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
    }
}

public sealed class SectionConfiguration : IEntityTypeConfiguration<Section>
{
    public void Configure(EntityTypeBuilder<Section> b)
    {
        b.Property(x => x.Name).HasMaxLength(40).IsRequired();
        b.HasIndex(x => new { x.ClassRoomId, x.Name }).IsUnique();
    }
}

public sealed class SubjectConfiguration : IEntityTypeConfiguration<Subject>
{
    public void Configure(EntityTypeBuilder<Subject> b)
    {
        b.Property(x => x.Code).HasMaxLength(30).IsRequired();
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public sealed class ClassSubjectConfiguration : IEntityTypeConfiguration<ClassSubject>
{
    public void Configure(EntityTypeBuilder<ClassSubject> b)
    {
        b.HasIndex(x => new { x.AcademicYearId, x.ClassRoomId, x.SubjectId }).IsUnique();
    }
}

public sealed class TeacherConfiguration : IEntityTypeConfiguration<Teacher>
{
    public void Configure(EntityTypeBuilder<Teacher> b)
    {
        b.Property(x => x.EmployeeCode).HasMaxLength(40).IsRequired();
        b.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.Qualification).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.EmployeeCode }).IsUnique();
        b.HasIndex(x => x.UserId).IsUnique();
        b.HasOne(x => x.User).WithOne(u => u.TeacherProfile).HasForeignKey<Teacher>(x => x.UserId);
    }
}

public sealed class StudentConfiguration : IEntityTypeConfiguration<Student>
{
    public void Configure(EntityTypeBuilder<Student> b)
    {
        b.Property(x => x.AdmissionNumber).HasMaxLength(50).IsRequired();
        b.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.Address).HasMaxLength(500);
        b.Property(x => x.EmergencyContact).HasMaxLength(30);
        b.HasIndex(x => new { x.TenantId, x.AdmissionNumber }).IsUnique();
        b.HasIndex(x => x.UserId).IsUnique();
        b.HasOne(x => x.User).WithOne(u => u.StudentProfile).HasForeignKey<Student>(x => x.UserId);
    }
}

public sealed class StudentEnrollmentConfiguration : IEntityTypeConfiguration<StudentEnrollment>
{
    public void Configure(EntityTypeBuilder<StudentEnrollment> b)
    {
        b.Property(x => x.RollNumber).HasMaxLength(30).IsRequired();
        b.HasIndex(x => new { x.StudentId, x.AcademicYearId }).IsUnique();
        b.HasIndex(x => new { x.AcademicYearId, x.SectionId, x.RollNumber }).IsUnique();
    }
}

public sealed class ParentConfiguration : IEntityTypeConfiguration<Parent>
{
    public void Configure(EntityTypeBuilder<Parent> b)
    {
        b.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.Occupation).HasMaxLength(120);
        b.Property(x => x.Relation).HasMaxLength(40);
        b.HasIndex(x => x.UserId).IsUnique();
        b.HasOne(x => x.User).WithOne(u => u.ParentProfile).HasForeignKey<Parent>(x => x.UserId);
    }
}

public sealed class ParentStudentConfiguration : IEntityTypeConfiguration<ParentStudent>
{
    public void Configure(EntityTypeBuilder<ParentStudent> b)
    {
        b.HasKey(x => new { x.ParentId, x.StudentId });
    }
}

public sealed class TeacherSubjectAssignmentConfiguration : IEntityTypeConfiguration<TeacherSubjectAssignment>
{
    public void Configure(EntityTypeBuilder<TeacherSubjectAssignment> b)
    {
        b.HasIndex(x => new { x.AcademicYearId, x.SectionId, x.ClassSubjectId, x.TeacherId }).IsUnique();
    }
}

public sealed class TimetableSlotConfiguration : IEntityTypeConfiguration<TimetableSlot>
{
    public void Configure(EntityTypeBuilder<TimetableSlot> b)
    {
        b.Property(x => x.Room).HasMaxLength(50);
        b.HasIndex(x => new { x.AcademicYearId, x.SectionId, x.DayOfWeek, x.PeriodNumber });
        b.HasIndex(x => new { x.AcademicYearId, x.TeacherId, x.DayOfWeek, x.StartTime });
    }
}

public sealed class TimetableSubstitutionConfiguration : IEntityTypeConfiguration<TimetableSubstitution>
{
    public void Configure(EntityTypeBuilder<TimetableSubstitution> b)
    {
        b.Property(x => x.Reason).HasMaxLength(300);
        b.HasIndex(x => new { x.TimetableSlotId, x.SubstitutionDate }).IsUnique();
    }
}

public sealed class AttendanceSessionConfiguration : IEntityTypeConfiguration<AttendanceSession>
{
    public void Configure(EntityTypeBuilder<AttendanceSession> b)
    {
        b.Property(x => x.QrTokenHash).HasMaxLength(128);
        b.HasIndex(x => new { x.SectionId, x.AttendanceDate, x.Mode });
    }
}

public sealed class AttendanceRecordConfiguration : IEntityTypeConfiguration<AttendanceRecord>
{
    public void Configure(EntityTypeBuilder<AttendanceRecord> b)
    {
        b.Property(x => x.Remarks).HasMaxLength(300);
        b.HasIndex(x => new { x.SessionId, x.StudentId }).IsUnique();
        b.HasIndex(x => x.StudentId);
    }
}

public sealed class LiveSessionConfiguration : IEntityTypeConfiguration<LiveSession>
{
    public void Configure(EntityTypeBuilder<LiveSession> b)
    {
        b.Property(x => x.Title).HasMaxLength(160).IsRequired();
        b.Property(x => x.Agenda).HasMaxLength(1000);
        b.Property(x => x.RoomName).HasMaxLength(64).IsRequired();
        b.Property(x => x.HostName).HasMaxLength(160).IsRequired();
        b.Property(x => x.CancelReason).HasMaxLength(300);
        b.HasIndex(x => x.RoomName).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Kind, x.ScheduledStartUtc });
        b.HasIndex(x => new { x.Status, x.ScheduledStartUtc });
        b.HasIndex(x => x.SectionId);
        b.HasIndex(x => x.StudentId);
    }
}

public sealed class LiveSessionParticipantConfiguration : IEntityTypeConfiguration<LiveSessionParticipant>
{
    public void Configure(EntityTypeBuilder<LiveSessionParticipant> b)
    {
        b.Property(x => x.DisplayName).HasMaxLength(160).IsRequired();
        b.Property(x => x.RoleCode).HasMaxLength(30).IsRequired();
        b.HasOne(x => x.LiveSession).WithMany(x => x.Participants).HasForeignKey(x => x.LiveSessionId);
        b.HasIndex(x => new { x.LiveSessionId, x.UserId }).IsUnique();
    }
}

public sealed class SubmissionConfiguration : IEntityTypeConfiguration<Submission>
{
    public void Configure(EntityTypeBuilder<Submission> b)
    {
        b.HasIndex(x => new { x.AssignmentId, x.StudentId }).IsUnique();
    }
}

public sealed class ExamAttemptConfiguration : IEntityTypeConfiguration<ExamAttempt>
{
    public void Configure(EntityTypeBuilder<ExamAttempt> b)
    {
        b.Property(x => x.ShuffleSeed).HasMaxLength(64).IsRequired();
        b.HasIndex(x => new { x.ExamId, x.StudentId, x.AttemptNumber }).IsUnique();
    }
}

public sealed class AttemptAnswerConfiguration : IEntityTypeConfiguration<AttemptAnswer>
{
    public void Configure(EntityTypeBuilder<AttemptAnswer> b)
    {
        b.HasIndex(x => new { x.AttemptId, x.ExamQuestionId }).IsUnique();
    }
}

public sealed class MarkEntryConfiguration : IEntityTypeConfiguration<MarkEntry>
{
    public void Configure(EntityTypeBuilder<MarkEntry> b)
    {
        b.Property(x => x.GradeCode).HasMaxLength(12);
        b.HasIndex(x => new { x.AcademicYearId, x.ExamTypeId, x.StudentId, x.SubjectId }).IsUnique();
    }
}

public sealed class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> b)
    {
        b.Property(x => x.OriginalFileName).HasMaxLength(260).IsRequired();
        b.Property(x => x.StorageKey).HasMaxLength(300).IsRequired();
        b.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
        b.Property(x => x.ChecksumSha256).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.StorageKey).IsUnique();
    }
}

public sealed class NoticeReadConfiguration : IEntityTypeConfiguration<NoticeRead>
{
    public void Configure(EntityTypeBuilder<NoticeRead> b)
    {
        b.HasKey(x => new { x.NoticeId, x.UserId });
    }
}

public sealed class FeeHeadConfiguration : IEntityTypeConfiguration<FeeHead>
{
    public void Configure(EntityTypeBuilder<FeeHead> b)
    {
        b.Property(x => x.Code).HasMaxLength(40).IsRequired();
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

public sealed class FeeStructureConfiguration : IEntityTypeConfiguration<FeeStructure>
{
    public void Configure(EntityTypeBuilder<FeeStructure> b)
    {
        b.Property(x => x.CurrencyCode).HasMaxLength(10).IsRequired();
        b.HasIndex(x => new { x.AcademicYearId, x.ClassRoomId });
    }
}

public sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> b)
    {
        b.Property(x => x.InvoiceNumber).HasMaxLength(50).IsRequired();
        b.Property(x => x.CurrencyCode).HasMaxLength(10).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.InvoiceNumber }).IsUnique();
        b.HasIndex(x => new { x.StudentId, x.AcademicYearId });
        b.HasIndex(x => new { x.Status, x.DueDate });
    }
}

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.Property(x => x.CurrencyCode).HasMaxLength(10).IsRequired();
        b.Property(x => x.GatewayOrderId).HasMaxLength(120);
        b.Property(x => x.GatewayPaymentId).HasMaxLength(120);
        b.Property(x => x.IdempotencyKey).HasMaxLength(120);
        b.Property(x => x.ReferenceNumber).HasMaxLength(120);
        b.HasIndex(x => x.GatewayOrderId).IsUnique();
        b.HasIndex(x => x.GatewayPaymentId).IsUnique();
        b.HasIndex(x => x.IdempotencyKey).IsUnique();
        b.HasIndex(x => new { x.Status, x.PaidAtUtc });
    }
}

public sealed class PaymentAllocationConfiguration : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> b)
    {
        b.HasIndex(x => new { x.PaymentId, x.InvoiceId });
    }
}

public sealed class ReceiptConfiguration : IEntityTypeConfiguration<Receipt>
{
    public void Configure(EntityTypeBuilder<Receipt> b)
    {
        b.Property(x => x.ReceiptNumber).HasMaxLength(50).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.ReceiptNumber }).IsUnique();
        b.HasIndex(x => x.PaymentId).IsUnique();
    }
}

public sealed class WebhookEventConfiguration : IEntityTypeConfiguration<WebhookEvent>
{
    public void Configure(EntityTypeBuilder<WebhookEvent> b)
    {
        b.Property(x => x.Provider).HasMaxLength(40).IsRequired();
        b.Property(x => x.ProviderEventId).HasMaxLength(160).IsRequired();
        b.HasIndex(x => new { x.Provider, x.ProviderEventId }).IsUnique();
    }
}

public sealed class NotificationTemplateConfiguration : IEntityTypeConfiguration<NotificationTemplate>
{
    public void Configure(EntityTypeBuilder<NotificationTemplate> b)
    {
        b.Property(x => x.Code).HasMaxLength(60).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class NotificationLogConfiguration : IEntityTypeConfiguration<NotificationLog>
{
    public void Configure(EntityTypeBuilder<NotificationLog> b)
    {
        b.Property(x => x.DedupKey).HasMaxLength(160);
        b.HasIndex(x => x.DedupKey).IsUnique();
        b.HasIndex(x => new { x.UserId, x.CreatedAtUtc });
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.Property(x => x.Action).HasMaxLength(80).IsRequired();
        b.Property(x => x.EntityType).HasMaxLength(80).IsRequired();
        b.Property(x => x.EntityId).HasMaxLength(80).IsRequired();
        b.Property(x => x.IpAddress).HasMaxLength(64);
        b.Property(x => x.CorrelationId).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.OccurredAtUtc });
        b.HasIndex(x => new { x.EntityType, x.EntityId });
        b.HasIndex(x => x.OccurredAtUtc);
    }
}

public sealed class SettingConfiguration : IEntityTypeConfiguration<Setting>
{
    public void Configure(EntityTypeBuilder<Setting> b)
    {
        b.Property(x => x.Key).HasMaxLength(100).IsRequired();
        b.Property(x => x.Category).HasMaxLength(40).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Key }).IsUnique();
    }
}

public sealed class NumberSequenceConfiguration : IEntityTypeConfiguration<NumberSequence>
{
    public void Configure(EntityTypeBuilder<NumberSequence> b)
    {
        b.Property(x => x.Key).HasMaxLength(40).IsRequired();
        b.Property(x => x.Prefix).HasMaxLength(20).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Key }).IsUnique();
    }
}
