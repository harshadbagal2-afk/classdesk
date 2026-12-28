using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Enums;

namespace ClassDesk.Domain.Entities.Operations;

public class TimetableSlot : SoftDeletableEntity, ITenantEntity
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

    public DayOfWeek DayOfWeek { get; set; }
    public int PeriodNumber { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public string? Room { get; set; }

    public ICollection<TimetableSubstitution> Substitutions { get; set; } = new List<TimetableSubstitution>();
}

public class TimetableSubstitution : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid TimetableSlotId { get; set; }
    public TimetableSlot TimetableSlot { get; set; } = null!;

    public DateOnly SubstitutionDate { get; set; }

    public Guid OriginalTeacherId { get; set; }
    public Teacher OriginalTeacher { get; set; } = null!;

    public Guid? SubstituteTeacherId { get; set; }
    public Teacher? SubstituteTeacher { get; set; }

    public string? Reason { get; set; }
    public SubstitutionStatus Status { get; set; } = SubstitutionStatus.Pending;

    public Guid? AssignedByUserId { get; set; }
    public User? AssignedByUser { get; set; }
}

public class AttendanceSession : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public Guid SectionId { get; set; }
    public Section Section { get; set; } = null!;

    /// <summary>Null when taken in daily (once-per-day) attendance mode.</summary>
    public Guid? SubjectId { get; set; }
    public Subject? Subject { get; set; }

    public Guid? TimetableSlotId { get; set; }
    public TimetableSlot? TimetableSlot { get; set; }

    public Guid MarkedByTeacherId { get; set; }
    public Teacher MarkedByTeacher { get; set; } = null!;

    public AttendanceMode Mode { get; set; } = AttendanceMode.Daily;
    public DateOnly AttendanceDate { get; set; }

    public string? QrTokenHash { get; set; }
    public DateTime? QrExpiresAtUtc { get; set; }
    public DateTime? LockedAtUtc { get; set; }

    public ICollection<AttendanceRecord> Records { get; set; } = new List<AttendanceRecord>();
}

public class AttendanceRecord : BaseEntity
{
    public Guid SessionId { get; set; }
    public AttendanceSession Session { get; set; } = null!;

    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public AttendanceStatus Status { get; set; } = AttendanceStatus.Present;
    public string? Remarks { get; set; }

    public Guid? MarkedViaLeaveId { get; set; }
    public LeaveRequest? MarkedViaLeave { get; set; }
}

public class LeaveRequest : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public Guid RequestedByUserId { get; set; }
    public User RequestedByUser { get; set; } = null!;

    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public string Reason { get; set; } = string.Empty;
    public LeaveRequestStatus Status { get; set; } = LeaveRequestStatus.Pending;

    public Guid? ReviewedByUserId { get; set; }
    public User? ReviewedByUser { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ReviewNote { get; set; }
}
