using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Enums;

namespace ClassDesk.Domain.Entities.Academic;

public class AcademicYear : BaseEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty; // e.g. 2026-27
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool IsActive { get; set; }
}

public class ClassRoom : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty; // e.g. Grade 9
    public int SortOrder { get; set; }

    public ICollection<Section> Sections { get; set; } = new List<Section>();
    public ICollection<ClassSubject> ClassSubjects { get; set; } = new List<ClassSubject>();
}

public class Section : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ClassRoomId { get; set; }
    public ClassRoom ClassRoom { get; set; } = null!;

    public string Name { get; set; } = string.Empty; // e.g. A
    public int Capacity { get; set; } = 40;

    public Guid? ClassTeacherId { get; set; }
    public Teacher? ClassTeacher { get; set; }
}

public class Subject : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public class ClassSubject : BaseEntity
{
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public Guid ClassRoomId { get; set; }
    public ClassRoom ClassRoom { get; set; } = null!;

    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;

    public bool IsElective { get; set; }
    public decimal DefaultMaxMarks { get; set; } = 100m;
    public decimal DefaultPassMarks { get; set; } = 35m;
}

public class Teacher : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public string EmployeeCode { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Qualification { get; set; }
    public DateOnly JoinedOn { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<TeacherSubjectAssignment> SubjectAssignments { get; set; } = new List<TeacherSubjectAssignment>();
}

public class Student : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public string AdmissionNumber { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public Gender Gender { get; set; } = Gender.Unspecified;
    public DateOnly? DateOfBirth { get; set; }
    public string? Address { get; set; }
    public string? EmergencyContact { get; set; }

    public Guid? PhotoAttachmentId { get; set; }
    public Attachment? PhotoAttachment { get; set; }

    public DateOnly AdmittedOn { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<StudentEnrollment> Enrollments { get; set; } = new List<StudentEnrollment>();
    public ICollection<ParentStudent> Parents { get; set; } = new List<ParentStudent>();
}

public class StudentEnrollment : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public Guid ClassRoomId { get; set; }
    public ClassRoom ClassRoom { get; set; } = null!;

    public Guid SectionId { get; set; }
    public Section Section { get; set; } = null!;

    public string RollNumber { get; set; } = string.Empty;
    public EnrollmentStatus Status { get; set; } = EnrollmentStatus.Active;
}

public class Parent : SoftDeletableEntity, ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public string FullName { get; set; } = string.Empty;
    public string? Occupation { get; set; }
    public string? Relation { get; set; }

    public ICollection<ParentStudent> Children { get; set; } = new List<ParentStudent>();
}

public class ParentStudent
{
    public Guid ParentId { get; set; }
    public Parent Parent { get; set; } = null!;

    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public bool IsPrimaryContact { get; set; }
}

public class TeacherSubjectAssignment : BaseEntity
{
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public Guid TeacherId { get; set; }
    public Teacher Teacher { get; set; } = null!;

    public Guid SectionId { get; set; }
    public Section Section { get; set; } = null!;

    public Guid ClassSubjectId { get; set; }
    public ClassSubject ClassSubject { get; set; } = null!;
}
