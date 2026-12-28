using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Common;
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
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ClassDesk.Infrastructure.Persistence;

public sealed class AppDbContext(
    DbContextOptions<AppDbContext> options,
    IDateTimeProvider clock,
    ICurrentTenant currentTenant)
    : DbContext(options), IAppDbContext
{
    // Referenced inside EF Core global query filters so EF parameterizes per execution.
    public Guid? CurrentTenantId => currentTenant.TenantId;
    public bool BypassTenantFilter => currentTenant.IsBypassed;

    // Platform
    public DbSet<Tenant> Tenants => Set<Tenant>();

    // Identity
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<DeviceToken> DeviceTokens => Set<DeviceToken>();

    // Academic
    public DbSet<AcademicYear> AcademicYears => Set<AcademicYear>();
    public DbSet<ClassRoom> ClassRooms => Set<ClassRoom>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<ClassSubject> ClassSubjects => Set<ClassSubject>();
    public DbSet<Teacher> Teachers => Set<Teacher>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<StudentEnrollment> StudentEnrollments => Set<StudentEnrollment>();
    public DbSet<Parent> Parents => Set<Parent>();
    public DbSet<ParentStudent> ParentStudents => Set<ParentStudent>();
    public DbSet<TeacherSubjectAssignment> TeacherSubjectAssignments => Set<TeacherSubjectAssignment>();

    // Operations
    public DbSet<TimetableSlot> TimetableSlots => Set<TimetableSlot>();
    public DbSet<TimetableSubstitution> TimetableSubstitutions => Set<TimetableSubstitution>();
    public DbSet<AttendanceSession> AttendanceSessions => Set<AttendanceSession>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();

    // Learning
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<ExamType> ExamTypes => Set<ExamType>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<QuestionOption> QuestionOptions => Set<QuestionOption>();
    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<ExamQuestion> ExamQuestions => Set<ExamQuestion>();
    public DbSet<ExamAttempt> ExamAttempts => Set<ExamAttempt>();
    public DbSet<AttemptAnswer> AttemptAnswers => Set<AttemptAnswer>();
    public DbSet<AttemptViolation> AttemptViolations => Set<AttemptViolation>();
    public DbSet<GradeScale> GradeScales => Set<GradeScale>();
    public DbSet<GradeBand> GradeBands => Set<GradeBand>();
    public DbSet<MarkEntry> MarkEntries => Set<MarkEntry>();

    // Communication
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<Notice> Notices => Set<Notice>();
    public DbSet<NoticeTarget> NoticeTargets => Set<NoticeTarget>();
    public DbSet<NoticeRead> NoticeReads => Set<NoticeRead>();
    public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();
    public DbSet<StudyMaterial> StudyMaterials => Set<StudyMaterial>();

    // Live video (parent–teacher meetings, online classes)
    public DbSet<LiveSession> LiveSessions => Set<LiveSession>();
    public DbSet<LiveSessionParticipant> LiveSessionParticipants => Set<LiveSessionParticipant>();

    // Finance
    public DbSet<FeeHead> FeeHeads => Set<FeeHead>();
    public DbSet<FeeStructure> FeeStructures => Set<FeeStructure>();
    public DbSet<FeeInstalment> FeeInstalments => Set<FeeInstalment>();
    public DbSet<Discount> Discounts => Set<Discount>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();

    // System
    public DbSet<NotificationTemplate> NotificationTemplates => Set<NotificationTemplate>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<NumberSequence> NumberSequences => Set<NumberSequence>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Enforce DB-agnostic enum-as-string and UTC DateTime converters globally.
        var utcConverter = new ValueConverter<DateTime, DateTime>(
            v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

        var nullableUtcConverter = new ValueConverter<DateTime?, DateTime?>(
            v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v,
            v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                if (property.ClrType == typeof(DateTime))
                {
                    property.SetValueConverter(utcConverter);
                }
                else if (property.ClrType == typeof(DateTime?))
                {
                    property.SetValueConverter(nullableUtcConverter);
                }
                else if (property.ClrType.IsEnum)
                {
                    var converterType = typeof(EnumToStringConverter<>).MakeGenericType(property.ClrType);
                    property.SetValueConverter((ValueConverter)Activator.CreateInstance(converterType)!);
                    property.SetMaxLength(50);
                }
                else if (Nullable.GetUnderlyingType(property.ClrType)?.IsEnum == true)
                {
                    var enumType = Nullable.GetUnderlyingType(property.ClrType)!;
                    var converterType = typeof(EnumToStringConverter<>).MakeGenericType(enumType);
                    property.SetValueConverter((ValueConverter)Activator.CreateInstance(converterType)!);
                    property.SetMaxLength(50);
                }
            }

            // Global query filters: combine soft-delete + fail-closed multi-tenant isolation.
            var clr = entityType.ClrType;
            var isSoft = typeof(ISoftDeletable).IsAssignableFrom(clr);
            var isTenant = typeof(ITenantEntity).IsAssignableFrom(clr);

            if (clr == typeof(User))
            {
                modelBuilder.Entity<User>().HasQueryFilter(e =>
                    !e.IsDeleted && (BypassTenantFilter || e.TenantId == CurrentTenantId));
            }
            else if (clr == typeof(AuditLog))
            {
                modelBuilder.Entity<AuditLog>().HasQueryFilter(e =>
                    BypassTenantFilter || e.TenantId == CurrentTenantId);
            }
            else if (isSoft && isTenant)
            {
                var method = typeof(AppDbContext)
                    .GetMethod(nameof(SetSoftDeleteAndTenantFilter), global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)!
                    .MakeGenericMethod(clr);
                method.Invoke(this, [modelBuilder]);
            }
            else if (isSoft)
            {
                var method = typeof(AppDbContext)
                    .GetMethod(nameof(SetSoftDeleteFilter), global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Static)!
                    .MakeGenericMethod(clr);
                method.Invoke(null, [modelBuilder]);
            }
            else if (isTenant)
            {
                var method = typeof(AppDbContext)
                    .GetMethod(nameof(SetTenantFilter), global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)!
                    .MakeGenericMethod(clr);
                method.Invoke(this, [modelBuilder]);
            }

            // Restrict cascade delete across all foreign keys by default to prevent accidental history/financial loss.
            foreach (var fk in entityType.GetForeignKeys())
            {
                if (fk.DeleteBehavior == DeleteBehavior.Cascade)
                {
                    fk.DeleteBehavior = DeleteBehavior.Restrict;
                }
            }
        }
    }

    private static void SetSoftDeleteFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ISoftDeletable
    {
        modelBuilder.Entity<TEntity>().HasQueryFilter(e => !e.IsDeleted);
    }

    private void SetTenantFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ITenantEntity
    {
        modelBuilder.Entity<TEntity>().HasQueryFilter(e => BypassTenantFilter || e.TenantId == CurrentTenantId);
    }

    private void SetSoftDeleteAndTenantFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ISoftDeletable, ITenantEntity
    {
        modelBuilder.Entity<TEntity>().HasQueryFilter(e => !e.IsDeleted && (BypassTenantFilter || e.TenantId == CurrentTenantId));
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.Entity is IAuditable auditable)
            {
                if (entry.State == EntityState.Added)
                {
                    if (auditable.CreatedAtUtc == default)
                        auditable.CreatedAtUtc = now;
                    auditable.UpdatedAtUtc = now;
                }
                else if (entry.State == EntityState.Modified)
                {
                    auditable.UpdatedAtUtc = now;
                }
            }

            if (entry.State == EntityState.Added)
            {
                if (entry.Entity is ITenantEntity tenantEntity && tenantEntity.TenantId == Guid.Empty)
                {
                    if (currentTenant.TenantId.HasValue)
                    {
                        tenantEntity.TenantId = currentTenant.TenantId.Value;
                    }
                    else
                    {
                        throw new InvalidOperationException(
                            $"Cannot insert tenant-scoped entity '{entry.Entity.GetType().Name}' without an active TenantId.");
                    }
                }
                else if (entry.Entity is User user && user.TenantId is null && !currentTenant.IsBypassed && currentTenant.TenantId.HasValue)
                {
                    user.TenantId = currentTenant.TenantId.Value;
                }
                else if (entry.Entity is AuditLog audit && audit.TenantId is null && currentTenant.TenantId.HasValue)
                {
                    audit.TenantId = currentTenant.TenantId.Value;
                }
            }

            if (entry.Entity is ISoftDeletable softDeletable && entry.State == EntityState.Deleted)
            {
                entry.State = EntityState.Modified;
                softDeletable.IsDeleted = true;
                softDeletable.DeletedAtUtc = now;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
