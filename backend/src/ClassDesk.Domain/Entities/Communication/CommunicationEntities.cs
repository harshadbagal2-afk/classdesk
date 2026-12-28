using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Enums;

namespace ClassDesk.Domain.Entities.Communication;

public class Attachment : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
    public string ChecksumSha256 { get; set; } = string.Empty;

    public Guid UploadedByUserId { get; set; }
    public User UploadedByUser { get; set; } = null!;
}

public class Notice : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AuthorUserId { get; set; }
    public User AuthorUser { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool IsPinned { get; set; }
    public DateTime PublishedAtUtc { get; set; }

    public Guid? AttachmentId { get; set; }
    public Attachment? Attachment { get; set; }

    public ICollection<NoticeTarget> Targets { get; set; } = new List<NoticeTarget>();
    public ICollection<NoticeRead> Reads { get; set; } = new List<NoticeRead>();
}

public class NoticeTarget : BaseEntity
{
    public Guid NoticeId { get; set; }
    public Notice Notice { get; set; } = null!;

    public NoticeTargetType TargetType { get; set; } = NoticeTargetType.All;
    public string? TargetValue { get; set; } // role code or entity Guid string
}

public class NoticeRead
{
    public Guid NoticeId { get; set; }
    public Notice Notice { get; set; } = null!;

    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public DateTime ReadAtUtc { get; set; }
}

public class CalendarEvent : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public CalendarEventType Type { get; set; } = CalendarEventType.Event;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
}

public class StudyMaterial : SoftDeletableEntity, ITenantEntity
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
    public string? Description { get; set; }
    public StudyMaterialType Type { get; set; } = StudyMaterialType.Pdf;

    public Guid? AttachmentId { get; set; }
    public Attachment? Attachment { get; set; }
    public string? ExternalUrl { get; set; }

    /// <summary>Whether students and parents may download/save the file (staff always can).
    /// Viewing inside the app works either way.</summary>
    public bool AllowDownload { get; set; } = true;
}
