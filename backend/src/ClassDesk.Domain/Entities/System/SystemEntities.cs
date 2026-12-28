using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Enums;

namespace ClassDesk.Domain.Entities.System;

public class NotificationTemplate : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public NotificationChannel Channel { get; set; }
    public string TitleTemplate { get; set; } = string.Empty;
    public string BodyTemplate { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public class NotificationLog : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public NotificationChannel Channel { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public NotificationStatus Status { get; set; } = NotificationStatus.Queued;
    public string? DedupKey { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime? SentAtUtc { get; set; }
}

public class AuditLog : BaseEntity
{
    public Guid? TenantId { get; set; }
    public Guid? ActorUserId { get; set; }
    public User? ActorUser { get; set; }

    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string? OldValuesJson { get; set; }
    public string? NewValuesJson { get; set; }
    public string? IpAddress { get; set; }
    public string? CorrelationId { get; set; }
    public DateTime OccurredAtUtc { get; set; }
}

public class Setting : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string ValueJson { get; set; } = "{}";
    public string Category { get; set; } = "SCHOOL"; // SCHOOL | ACADEMIC | ATTENDANCE | FEES | EXAM | GATEWAY
    public string? Description { get; set; }
}

public class NumberSequence : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Key { get; set; } = string.Empty; // INVOICE | RECEIPT | ADMISSION
    public string Prefix { get; set; } = string.Empty;
    public long NextValue { get; set; } = 1;
}
