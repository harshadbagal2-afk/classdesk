using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Operations;
using ClassDesk.Domain.Enums;

namespace ClassDesk.Domain.Entities.Live;

/// <summary>
/// A live video call held inside ClassDesk: a parent–teacher meeting about one student, or an online class
/// for one section. The audio and video run on the video service (LiveKit); this row records who may join,
/// when, and what happened.
/// </summary>
public class LiveSession : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public LiveSessionKind Kind { get; set; }
    public LiveSessionStatus Status { get; set; } = LiveSessionStatus.Scheduled;

    public string Title { get; set; } = string.Empty;
    public string? Agenda { get; set; }

    public DateTime ScheduledStartUtc { get; set; }
    public int DurationMinutes { get; set; }
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? EndedAtUtc { get; set; }

    /// <summary>
    /// True when the host (or an admin, or the overtime clean-up) ended the call. False when the video service
    /// closed it because everyone left — the host may then reopen it until the booked end time.
    /// </summary>
    public bool ClosedByHost { get; set; }

    /// <summary>Name of the call on the video service. Unique.</summary>
    public string RoomName { get; set; } = string.Empty;

    /// <summary>Runs the call: starts it, can mute or remove people, and ends it.</summary>
    public Guid HostUserId { get; set; }

    /// <summary>The host's name when the call was booked (kept here so the call shows even if that account changes).</summary>
    public string HostName { get; set; } = string.Empty;

    /// <summary>The teacher in charge (also the teacher shown for attendance).</summary>
    public Guid? TeacherId { get; set; }
    public Teacher? Teacher { get; set; }

    /// <summary>Parent meeting: the student it is about. That student's parents are invited.</summary>
    public Guid? StudentId { get; set; }
    public Student? Student { get; set; }

    /// <summary>Online class: the academic year and section whose students attend.</summary>
    public Guid? AcademicYearId { get; set; }
    public Guid? SectionId { get; set; }
    public Section? Section { get; set; }
    public Guid? SubjectId { get; set; }
    public Subject? Subject { get; set; }

    /// <summary>Online class: the timetable period it replaces, when started from the timetable.</summary>
    public Guid? TimetableSlotId { get; set; }
    public TimetableSlot? TimetableSlot { get; set; }

    /// <summary>Online class: fill in attendance from who joined when the class ends.</summary>
    public bool AutoAttendance { get; set; } = true;

    /// <summary>The attendance sheet filled in from this class, once it ended.</summary>
    public Guid? AttendanceSessionId { get; set; }

    /// <summary>
    /// The video service reported people joining and leaving for this call, so join times are exact.
    /// Without those reports, being let in by ClassDesk counts as joining.
    /// </summary>
    public bool HasProviderEvents { get; set; }

    public string? CancelReason { get; set; }
    public Guid CreatedByUserId { get; set; }

    public ICollection<LiveSessionParticipant> Participants { get; set; } = new List<LiveSessionParticipant>();
}

/// <summary>One person's time in a live call (added when ClassDesk first lets them in).</summary>
public class LiveSessionParticipant : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid LiveSessionId { get; set; }
    public LiveSession LiveSession { get; set; } = null!;

    public Guid UserId { get; set; }
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>HOST, TEACHER, ADMIN, STUDENT or PARENT — how this person takes part.</summary>
    public string RoleCode { get; set; } = string.Empty;

    /// <summary>Set for students (online class attendance).</summary>
    public Guid? StudentId { get; set; }

    /// <summary>When ClassDesk last handed this person a pass to join.</summary>
    public DateTime? JoinRequestedAtUtc { get; set; }
    public DateTime? FirstJoinedAtUtc { get; set; }
    /// <summary>Start of the current visit while <see cref="IsOnline"/>.</summary>
    public DateTime? LastJoinedAtUtc { get; set; }
    public DateTime? LastLeftAtUtc { get; set; }
    /// <summary>Time spent in the call over all visits, up to the last time they left.</summary>
    public int TotalSeconds { get; set; }
    public int JoinCount { get; set; }
    public bool IsOnline { get; set; }

    /// <summary>The host took this person out of the call; they can't join it again.</summary>
    public DateTime? RemovedAtUtc { get; set; }
}
