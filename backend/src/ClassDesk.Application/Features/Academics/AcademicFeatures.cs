using System.Text.Json;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Academics;

public sealed record AcademicYearDto(Guid Id, string Name, DateOnly StartDate, DateOnly EndDate, bool IsActive);
public sealed record SaveAcademicYearRequest(string Name, DateOnly StartDate, DateOnly EndDate, bool SetActive = false);

public sealed record SectionSummaryDto(
    Guid Id,
    Guid ClassRoomId,
    string ClassRoomName,
    string Name,
    int Capacity,
    Guid? ClassTeacherId,
    string? ClassTeacherName,
    int StudentCount);

public sealed record ClassRoomDto(Guid Id, string Name, int SortOrder, IReadOnlyList<SectionSummaryDto> Sections);
public sealed record SaveClassRoomRequest(string Name, int SortOrder);
public sealed record SaveSectionRequest(Guid ClassRoomId, string Name, int Capacity, Guid? ClassTeacherId);

public sealed record SubjectDto(Guid Id, string Code, string Name, bool IsActive);
public sealed record SaveSubjectRequest(string Code, string Name, bool IsActive = true);

public sealed record ClassSubjectDto(
    Guid Id,
    Guid AcademicYearId,
    Guid ClassRoomId,
    string ClassRoomName,
    Guid SubjectId,
    string SubjectCode,
    string SubjectName,
    bool IsElective,
    decimal DefaultMaxMarks,
    decimal DefaultPassMarks);
public sealed record SaveClassSubjectRequest(
    Guid AcademicYearId,
    Guid ClassRoomId,
    Guid SubjectId,
    bool IsElective = false,
    decimal DefaultMaxMarks = 100m,
    decimal DefaultPassMarks = 35m);

public sealed record TeacherAssignmentDto(
    Guid Id,
    Guid AcademicYearId,
    Guid TeacherId,
    string TeacherName,
    Guid SectionId,
    string ClassRoomName,
    string SectionName,
    Guid ClassSubjectId,
    string SubjectCode,
    string SubjectName);
public sealed record SaveTeacherAssignmentRequest(
    Guid AcademicYearId,
    Guid TeacherId,
    Guid SectionId,
    Guid ClassSubjectId);

public sealed record PromoteStudentItem(Guid StudentId, EnrollmentStatus Outcome, Guid? TargetSectionId = null, string? NewRollNumber = null);
public sealed record PromoteStudentsRequest(
    Guid SourceAcademicYearId,
    Guid TargetAcademicYearId,
    IReadOnlyList<PromoteStudentItem> Items);
public sealed record PromoteStudentsResult(int ProcessedCount, int PromotedCount, int DetainedCount, int GraduatedCount, int TransferredCount);

public sealed class SaveAcademicYearValidator : AbstractValidator<SaveAcademicYearRequest>
{
    public SaveAcademicYearValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(30);
        RuleFor(x => x.EndDate).GreaterThan(x => x.StartDate).WithMessage("End date must be after start date.");
    }
}

public sealed class SaveClassRoomValidator : AbstractValidator<SaveClassRoomRequest>
{
    public SaveClassRoomValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(80);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 100);
    }
}

public sealed class SaveSectionValidator : AbstractValidator<SaveSectionRequest>
{
    public SaveSectionValidator()
    {
        RuleFor(x => x.ClassRoomId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Capacity).InclusiveBetween(1, 500);
    }
}

public sealed class SaveSubjectValidator : AbstractValidator<SaveSubjectRequest>
{
    public SaveSubjectValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(30);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
    }
}

public sealed class SaveClassSubjectValidator : AbstractValidator<SaveClassSubjectRequest>
{
    public SaveClassSubjectValidator()
    {
        RuleFor(x => x.AcademicYearId).NotEmpty();
        RuleFor(x => x.ClassRoomId).NotEmpty();
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.DefaultMaxMarks).GreaterThan(0);
        RuleFor(x => x.DefaultPassMarks).GreaterThanOrEqualTo(0)
            .LessThanOrEqualTo(x => x.DefaultMaxMarks).WithMessage("Pass marks cannot be more than maximum marks.");
    }
}

public sealed class SaveTeacherAssignmentValidator : AbstractValidator<SaveTeacherAssignmentRequest>
{
    public SaveTeacherAssignmentValidator()
    {
        RuleFor(x => x.AcademicYearId).NotEmpty();
        RuleFor(x => x.TeacherId).NotEmpty();
        RuleFor(x => x.SectionId).NotEmpty();
        RuleFor(x => x.ClassSubjectId).NotEmpty();
    }
}

public sealed class PromoteStudentsValidator : AbstractValidator<PromoteStudentsRequest>
{
    public PromoteStudentsValidator()
    {
        RuleFor(x => x.SourceAcademicYearId).NotEmpty();
        RuleFor(x => x.TargetAcademicYearId).NotEmpty();
        RuleFor(x => x.Items).NotEmpty().WithMessage("Select at least one student to promote.");
    }
}

public interface IAcademicService
{
    Task<IReadOnlyList<AcademicYearDto>> GetYearsAsync(CancellationToken ct = default);
    Task<AcademicYearDto> CreateYearAsync(SaveAcademicYearRequest request, CancellationToken ct = default);
    Task<AcademicYearDto> UpdateYearAsync(Guid id, SaveAcademicYearRequest request, CancellationToken ct = default);
    Task<AcademicYearDto> ActivateYearAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<ClassRoomDto>> GetClassesAsync(Guid? academicYearId = null, CancellationToken ct = default);
    Task<ClassRoomDto> CreateClassAsync(SaveClassRoomRequest request, CancellationToken ct = default);
    Task<ClassRoomDto> UpdateClassAsync(Guid id, SaveClassRoomRequest request, CancellationToken ct = default);
    Task DeleteClassAsync(Guid id, CancellationToken ct = default);

    Task<SectionSummaryDto> CreateSectionAsync(SaveSectionRequest request, CancellationToken ct = default);
    Task<SectionSummaryDto> UpdateSectionAsync(Guid id, SaveSectionRequest request, CancellationToken ct = default);
    Task DeleteSectionAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<SubjectDto>> GetSubjectsAsync(CancellationToken ct = default);
    Task<SubjectDto> CreateSubjectAsync(SaveSubjectRequest request, CancellationToken ct = default);
    Task<SubjectDto> UpdateSubjectAsync(Guid id, SaveSubjectRequest request, CancellationToken ct = default);
    Task DeleteSubjectAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<ClassSubjectDto>> GetClassSubjectsAsync(Guid academicYearId, Guid? classRoomId = null, CancellationToken ct = default);
    Task<ClassSubjectDto> AddClassSubjectAsync(SaveClassSubjectRequest request, CancellationToken ct = default);
    Task DeleteClassSubjectAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<TeacherAssignmentDto>> GetTeacherAssignmentsAsync(Guid academicYearId, Guid? sectionId = null, Guid? teacherId = null, CancellationToken ct = default);
    Task<TeacherAssignmentDto> AddTeacherAssignmentAsync(SaveTeacherAssignmentRequest request, CancellationToken ct = default);
    Task DeleteTeacherAssignmentAsync(Guid id, CancellationToken ct = default);

    Task<PromoteStudentsResult> PromoteStudentsAsync(PromoteStudentsRequest request, CancellationToken ct = default);
}

public sealed class AcademicService(IAppDbContext db, ICurrentUser currentUser, IDateTimeProvider clock) : IAcademicService
{
    public async Task<IReadOnlyList<AcademicYearDto>> GetYearsAsync(CancellationToken ct = default) =>
        await db.AcademicYears.AsNoTracking()
            .OrderByDescending(y => y.IsActive)
            .ThenByDescending(y => y.StartDate)
            .Select(y => new AcademicYearDto(y.Id, y.Name, y.StartDate, y.EndDate, y.IsActive))
            .ToListAsync(ct);

    public async Task<AcademicYearDto> CreateYearAsync(SaveAcademicYearRequest request, CancellationToken ct = default)
    {
        var name = request.Name.Trim();
        if (await db.AcademicYears.AnyAsync(y => y.Name == name, ct))
            throw new DomainException("ACADEMIC_YEAR_EXISTS", $"Academic year '{name}' already exists.", 409);

        if (request.SetActive)
        {
            var actives = await db.AcademicYears.Where(y => y.IsActive).ToListAsync(ct);
            foreach (var y in actives) y.IsActive = false;
        }

        var year = new AcademicYear { Name = name, StartDate = request.StartDate, EndDate = request.EndDate, IsActive = request.SetActive };
        db.AcademicYears.Add(year);
        Audit("ACADEMIC_YEAR_CREATED", nameof(AcademicYear), year.Id.ToString(), null, year);
        await db.SaveChangesAsync(ct);
        return new AcademicYearDto(year.Id, year.Name, year.StartDate, year.EndDate, year.IsActive);
    }

    public async Task<AcademicYearDto> UpdateYearAsync(Guid id, SaveAcademicYearRequest request, CancellationToken ct = default)
    {
        var year = await db.AcademicYears.FirstOrDefaultAsync(y => y.Id == id, ct)
            ?? throw new DomainException("ACADEMIC_YEAR_NOT_FOUND", "Academic year not found.", 404);

        var name = request.Name.Trim();
        if (await db.AcademicYears.AnyAsync(y => y.Id != id && y.Name == name, ct))
            throw new DomainException("ACADEMIC_YEAR_EXISTS", $"Academic year '{name}' already exists.", 409);

        var oldVal = new { year.Name, year.StartDate, year.EndDate, year.IsActive };
        year.Name = name;
        year.StartDate = request.StartDate;
        year.EndDate = request.EndDate;
        if (request.SetActive)
        {
            var actives = await db.AcademicYears.Where(y => y.Id != id && y.IsActive).ToListAsync(ct);
            foreach (var y in actives) y.IsActive = false;
            year.IsActive = true;
        }

        Audit("ACADEMIC_YEAR_UPDATED", nameof(AcademicYear), year.Id.ToString(), oldVal, new { year.Name, year.StartDate, year.EndDate, year.IsActive });
        await db.SaveChangesAsync(ct);
        return new AcademicYearDto(year.Id, year.Name, year.StartDate, year.EndDate, year.IsActive);
    }

    public async Task<AcademicYearDto> ActivateYearAsync(Guid id, CancellationToken ct = default)
    {
        var year = await db.AcademicYears.FirstOrDefaultAsync(y => y.Id == id, ct)
            ?? throw new DomainException("ACADEMIC_YEAR_NOT_FOUND", "Academic year not found.", 404);

        var all = await db.AcademicYears.ToListAsync(ct);
        foreach (var y in all) y.IsActive = y.Id == id;

        Audit("ACADEMIC_YEAR_ACTIVATED", nameof(AcademicYear), year.Id.ToString(), null, new { year.Name });
        await db.SaveChangesAsync(ct);
        return new AcademicYearDto(year.Id, year.Name, year.StartDate, year.EndDate, year.IsActive);
    }

    public async Task<IReadOnlyList<ClassRoomDto>> GetClassesAsync(Guid? academicYearId = null, CancellationToken ct = default)
    {
        var targetYearId = academicYearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);

        var classes = await db.ClassRooms.AsNoTracking()
            .Include(c => c.Sections)
                .ThenInclude(s => s.ClassTeacher)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ToListAsync(ct);

        var counts = targetYearId.HasValue
            ? await db.StudentEnrollments.AsNoTracking()
                .Where(e => e.AcademicYearId == targetYearId.Value && e.Status == EnrollmentStatus.Active)
                .GroupBy(e => e.SectionId)
                .Select(g => new { SectionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.SectionId, x => x.Count, ct)
            : new Dictionary<Guid, int>();

        return classes.Select(c => new ClassRoomDto(
            c.Id,
            c.Name,
            c.SortOrder,
            c.Sections
                .OrderBy(s => s.Name)
                .Select(s => new SectionSummaryDto(
                    s.Id,
                    c.Id,
                    c.Name,
                    s.Name,
                    s.Capacity,
                    s.ClassTeacherId,
                    s.ClassTeacher?.FullName,
                    counts.GetValueOrDefault(s.Id, 0)))
                .ToList()))
            .ToList();
    }

    public async Task<ClassRoomDto> CreateClassAsync(SaveClassRoomRequest request, CancellationToken ct = default)
    {
        var name = request.Name.Trim();
        if (await db.ClassRooms.AnyAsync(c => c.Name == name, ct))
            throw new DomainException("CLASS_EXISTS", $"Class '{name}' already exists.", 409);

        var cls = new ClassRoom { Name = name, SortOrder = request.SortOrder };
        db.ClassRooms.Add(cls);
        Audit("CLASS_CREATED", nameof(ClassRoom), cls.Id.ToString(), null, new { cls.Name, cls.SortOrder });
        await db.SaveChangesAsync(ct);
        return new ClassRoomDto(cls.Id, cls.Name, cls.SortOrder, []);
    }

    public async Task<ClassRoomDto> UpdateClassAsync(Guid id, SaveClassRoomRequest request, CancellationToken ct = default)
    {
        var cls = await db.ClassRooms.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new DomainException("CLASS_NOT_FOUND", "Class not found.", 404);

        var name = request.Name.Trim();
        if (await db.ClassRooms.AnyAsync(c => c.Id != id && c.Name == name, ct))
            throw new DomainException("CLASS_EXISTS", $"Class '{name}' already exists.", 409);

        var old = new { cls.Name, cls.SortOrder };
        cls.Name = name;
        cls.SortOrder = request.SortOrder;
        Audit("CLASS_UPDATED", nameof(ClassRoom), cls.Id.ToString(), old, new { cls.Name, cls.SortOrder });
        await db.SaveChangesAsync(ct);

        return (await GetClassesAsync(null, ct)).First(c => c.Id == id);
    }

    public async Task DeleteClassAsync(Guid id, CancellationToken ct = default)
    {
        var cls = await db.ClassRooms.Include(c => c.Sections).FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new DomainException("CLASS_NOT_FOUND", "Class not found.", 404);

        if (cls.Sections.Count > 0)
            throw new DomainException("CLASS_HAS_SECTIONS", "Remove or reassign all sections before deleting this class.", 409);

        db.ClassRooms.Remove(cls);
        Audit("CLASS_DELETED", nameof(ClassRoom), cls.Id.ToString(), new { cls.Name }, null);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SectionSummaryDto> CreateSectionAsync(SaveSectionRequest request, CancellationToken ct = default)
    {
        var cls = await db.ClassRooms.FirstOrDefaultAsync(c => c.Id == request.ClassRoomId, ct)
            ?? throw new DomainException("CLASS_NOT_FOUND", "Class not found.", 404);

        var name = request.Name.Trim();
        if (await db.Sections.AnyAsync(s => s.ClassRoomId == request.ClassRoomId && s.Name == name, ct))
            throw new DomainException("SECTION_EXISTS", $"Section '{name}' already exists in {cls.Name}.", 409);

        string? teacherName = null;
        if (request.ClassTeacherId.HasValue)
        {
            var teacher = await db.Teachers.FirstOrDefaultAsync(t => t.Id == request.ClassTeacherId.Value && t.IsActive, ct)
                ?? throw new DomainException("TEACHER_NOT_FOUND", "Selected class teacher was not found or is inactive.", 404);
            teacherName = teacher.FullName;
        }

        var section = new Section
        {
            ClassRoomId = cls.Id,
            Name = name,
            Capacity = request.Capacity,
            ClassTeacherId = request.ClassTeacherId
        };
        db.Sections.Add(section);
        Audit("SECTION_CREATED", nameof(Section), section.Id.ToString(), null, new { ClassName = cls.Name, SectionName = section.Name, section.Capacity, section.ClassTeacherId });
        await db.SaveChangesAsync(ct);

        return new SectionSummaryDto(section.Id, cls.Id, cls.Name, section.Name, section.Capacity, section.ClassTeacherId, teacherName, 0);
    }

    public async Task<SectionSummaryDto> UpdateSectionAsync(Guid id, SaveSectionRequest request, CancellationToken ct = default)
    {
        var section = await db.Sections.Include(s => s.ClassRoom).FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new DomainException("SECTION_NOT_FOUND", "Section not found.", 404);

        var name = request.Name.Trim();
        if (await db.Sections.AnyAsync(s => s.Id != id && s.ClassRoomId == section.ClassRoomId && s.Name == name, ct))
            throw new DomainException("SECTION_EXISTS", $"Section '{name}' already exists in this class.", 409);

        string? teacherName = null;
        if (request.ClassTeacherId.HasValue)
        {
            var teacher = await db.Teachers.FirstOrDefaultAsync(t => t.Id == request.ClassTeacherId.Value && t.IsActive, ct)
                ?? throw new DomainException("TEACHER_NOT_FOUND", "Selected class teacher was not found or is inactive.", 404);
            teacherName = teacher.FullName;
        }

        var old = new { section.Name, section.Capacity, section.ClassTeacherId };
        section.Name = name;
        section.Capacity = request.Capacity;
        section.ClassTeacherId = request.ClassTeacherId;
        Audit("SECTION_UPDATED", nameof(Section), section.Id.ToString(), old, new { section.Name, section.Capacity, section.ClassTeacherId });
        await db.SaveChangesAsync(ct);

        var count = await db.StudentEnrollments.CountAsync(e => e.SectionId == section.Id && e.Status == EnrollmentStatus.Active, ct);
        return new SectionSummaryDto(section.Id, section.ClassRoomId, section.ClassRoom.Name, section.Name, section.Capacity, section.ClassTeacherId, teacherName, count);
    }

    public async Task DeleteSectionAsync(Guid id, CancellationToken ct = default)
    {
        var section = await db.Sections.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new DomainException("SECTION_NOT_FOUND", "Section not found.", 404);

        var hasActiveStudents = await db.StudentEnrollments.AnyAsync(e => e.SectionId == id && e.Status == EnrollmentStatus.Active, ct);
        if (hasActiveStudents)
            throw new DomainException("SECTION_HAS_STUDENTS", "Move or promote active students before deleting this section.", 409);

        db.Sections.Remove(section);
        Audit("SECTION_DELETED", nameof(Section), section.Id.ToString(), new { section.Name }, null);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SubjectDto>> GetSubjectsAsync(CancellationToken ct = default) =>
        await db.Subjects.AsNoTracking()
            .OrderBy(s => s.Name)
            .Select(s => new SubjectDto(s.Id, s.Code, s.Name, s.IsActive))
            .ToListAsync(ct);

    public async Task<SubjectDto> CreateSubjectAsync(SaveSubjectRequest request, CancellationToken ct = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.Subjects.AnyAsync(s => s.Code == code, ct))
            throw new DomainException("SUBJECT_CODE_EXISTS", $"Subject code '{code}' already exists.", 409);

        var subject = new Subject { Code = code, Name = request.Name.Trim(), IsActive = request.IsActive };
        db.Subjects.Add(subject);
        Audit("SUBJECT_CREATED", nameof(Subject), subject.Id.ToString(), null, new { subject.Code, subject.Name });
        await db.SaveChangesAsync(ct);
        return new SubjectDto(subject.Id, subject.Code, subject.Name, subject.IsActive);
    }

    public async Task<SubjectDto> UpdateSubjectAsync(Guid id, SaveSubjectRequest request, CancellationToken ct = default)
    {
        var subject = await db.Subjects.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new DomainException("SUBJECT_NOT_FOUND", "Subject not found.", 404);

        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.Subjects.AnyAsync(s => s.Id != id && s.Code == code, ct))
            throw new DomainException("SUBJECT_CODE_EXISTS", $"Subject code '{code}' already exists.", 409);

        var old = new { subject.Code, subject.Name, subject.IsActive };
        subject.Code = code;
        subject.Name = request.Name.Trim();
        subject.IsActive = request.IsActive;
        Audit("SUBJECT_UPDATED", nameof(Subject), subject.Id.ToString(), old, new { subject.Code, subject.Name, subject.IsActive });
        await db.SaveChangesAsync(ct);
        return new SubjectDto(subject.Id, subject.Code, subject.Name, subject.IsActive);
    }

    public async Task DeleteSubjectAsync(Guid id, CancellationToken ct = default)
    {
        var subject = await db.Subjects.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new DomainException("SUBJECT_NOT_FOUND", "Subject not found.", 404);

        var mapped = await db.ClassSubjects.AnyAsync(cs => cs.SubjectId == id, ct);
        if (mapped)
            throw new DomainException("SUBJECT_IN_USE", "Remove this subject from classes before deleting it.", 409);

        db.Subjects.Remove(subject);
        Audit("SUBJECT_DELETED", nameof(Subject), subject.Id.ToString(), new { subject.Code, subject.Name }, null);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ClassSubjectDto>> GetClassSubjectsAsync(Guid academicYearId, Guid? classRoomId = null, CancellationToken ct = default)
    {
        var q = db.ClassSubjects.AsNoTracking()
            .Include(cs => cs.ClassRoom)
            .Include(cs => cs.Subject)
            .Where(cs => cs.AcademicYearId == academicYearId);

        if (classRoomId.HasValue)
            q = q.Where(cs => cs.ClassRoomId == classRoomId.Value);

        return await q
            .OrderBy(cs => cs.ClassRoom.SortOrder)
            .ThenBy(cs => cs.Subject.Name)
            .Select(cs => new ClassSubjectDto(
                cs.Id, cs.AcademicYearId, cs.ClassRoomId, cs.ClassRoom.Name,
                cs.SubjectId, cs.Subject.Code, cs.Subject.Name,
                cs.IsElective, cs.DefaultMaxMarks, cs.DefaultPassMarks))
            .ToListAsync(ct);
    }

    public async Task<ClassSubjectDto> AddClassSubjectAsync(SaveClassSubjectRequest request, CancellationToken ct = default)
    {
        var exists = await db.ClassSubjects.AnyAsync(
            cs => cs.AcademicYearId == request.AcademicYearId &&
                  cs.ClassRoomId == request.ClassRoomId &&
                  cs.SubjectId == request.SubjectId, ct);
        if (exists)
            throw new DomainException("CLASS_SUBJECT_EXISTS", "This subject is already mapped to the selected class for this academic year.", 409);

        var cls = await db.ClassRooms.FirstOrDefaultAsync(c => c.Id == request.ClassRoomId, ct)
            ?? throw new DomainException("CLASS_NOT_FOUND", "Class not found.", 404);
        var sub = await db.Subjects.FirstOrDefaultAsync(s => s.Id == request.SubjectId, ct)
            ?? throw new DomainException("SUBJECT_NOT_FOUND", "Subject not found.", 404);

        var cs = new ClassSubject
        {
            AcademicYearId = request.AcademicYearId,
            ClassRoomId = request.ClassRoomId,
            SubjectId = request.SubjectId,
            IsElective = request.IsElective,
            DefaultMaxMarks = request.DefaultMaxMarks,
            DefaultPassMarks = request.DefaultPassMarks
        };
        db.ClassSubjects.Add(cs);
        Audit("CLASS_SUBJECT_ADDED", nameof(ClassSubject), cs.Id.ToString(), null, new { cls.Name, Subject = sub.Name });
        await db.SaveChangesAsync(ct);

        return new ClassSubjectDto(cs.Id, cs.AcademicYearId, cls.Id, cls.Name, sub.Id, sub.Code, sub.Name, cs.IsElective, cs.DefaultMaxMarks, cs.DefaultPassMarks);
    }

    public async Task DeleteClassSubjectAsync(Guid id, CancellationToken ct = default)
    {
        var cs = await db.ClassSubjects.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainException("CLASS_SUBJECT_NOT_FOUND", "Curriculum mapping not found.", 404);

        if (await db.TeacherSubjectAssignments.AnyAsync(a => a.ClassSubjectId == id, ct))
            throw new DomainException("CLASS_SUBJECT_ASSIGNED", "Remove teacher assignments for this subject first.", 409);

        db.ClassSubjects.Remove(cs);
        Audit("CLASS_SUBJECT_REMOVED", nameof(ClassSubject), id.ToString(), null, null);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<TeacherAssignmentDto>> GetTeacherAssignmentsAsync(
        Guid academicYearId, Guid? sectionId = null, Guid? teacherId = null, CancellationToken ct = default)
    {
        var q = db.TeacherSubjectAssignments.AsNoTracking()
            .Include(a => a.Teacher)
            .Include(a => a.Section).ThenInclude(s => s.ClassRoom)
            .Include(a => a.ClassSubject).ThenInclude(cs => cs.Subject)
            .Where(a => a.AcademicYearId == academicYearId);

        if (sectionId.HasValue) q = q.Where(a => a.SectionId == sectionId.Value);
        if (teacherId.HasValue) q = q.Where(a => a.TeacherId == teacherId.Value);

        return await q
            .OrderBy(a => a.Section.ClassRoom.SortOrder)
            .ThenBy(a => a.Section.Name)
            .ThenBy(a => a.ClassSubject.Subject.Name)
            .Select(a => new TeacherAssignmentDto(
                a.Id, a.AcademicYearId, a.TeacherId, a.Teacher.FullName,
                a.SectionId, a.Section.ClassRoom.Name, a.Section.Name,
                a.ClassSubjectId, a.ClassSubject.Subject.Code, a.ClassSubject.Subject.Name))
            .ToListAsync(ct);
    }

    public async Task<TeacherAssignmentDto> AddTeacherAssignmentAsync(SaveTeacherAssignmentRequest request, CancellationToken ct = default)
    {
        var teacher = await db.Teachers.FirstOrDefaultAsync(t => t.Id == request.TeacherId, ct)
            ?? throw new DomainException("TEACHER_NOT_FOUND", "Teacher not found.", 404);
        var section = await db.Sections.Include(s => s.ClassRoom).FirstOrDefaultAsync(s => s.Id == request.SectionId, ct)
            ?? throw new DomainException("SECTION_NOT_FOUND", "Section not found.", 404);
        var cs = await db.ClassSubjects.Include(x => x.Subject).FirstOrDefaultAsync(x => x.Id == request.ClassSubjectId, ct)
            ?? throw new DomainException("CLASS_SUBJECT_NOT_FOUND", "Class subject mapping not found.", 404);

        if (cs.ClassRoomId != section.ClassRoomId)
            throw new DomainException("ASSIGNMENT_CLASS_MISMATCH", "The selected subject does not belong to this section's class.", 400);

        var dup = await db.TeacherSubjectAssignments.AnyAsync(a =>
            a.AcademicYearId == request.AcademicYearId &&
            a.TeacherId == request.TeacherId &&
            a.SectionId == request.SectionId &&
            a.ClassSubjectId == request.ClassSubjectId, ct);
        if (dup)
            throw new DomainException("ASSIGNMENT_EXISTS", "This teacher is already assigned to this subject and section.", 409);

        var entity = new TeacherSubjectAssignment
        {
            AcademicYearId = request.AcademicYearId,
            TeacherId = request.TeacherId,
            SectionId = request.SectionId,
            ClassSubjectId = request.ClassSubjectId
        };
        db.TeacherSubjectAssignments.Add(entity);
        Audit("TEACHER_ASSIGNMENT_ADDED", nameof(TeacherSubjectAssignment), entity.Id.ToString(), null,
            new { Teacher = teacher.FullName, Section = $"{section.ClassRoom.Name} {section.Name}", Subject = cs.Subject.Name });
        await db.SaveChangesAsync(ct);

        return new TeacherAssignmentDto(entity.Id, entity.AcademicYearId, teacher.Id, teacher.FullName,
            section.Id, section.ClassRoom.Name, section.Name, cs.Id, cs.Subject.Code, cs.Subject.Name);
    }

    public async Task DeleteTeacherAssignmentAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.TeacherSubjectAssignments.FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new DomainException("ASSIGNMENT_NOT_FOUND", "Assignment not found.", 404);

        db.TeacherSubjectAssignments.Remove(entity);
        Audit("TEACHER_ASSIGNMENT_REMOVED", nameof(TeacherSubjectAssignment), id.ToString(), null, null);
        await db.SaveChangesAsync(ct);
    }

    public async Task<PromoteStudentsResult> PromoteStudentsAsync(PromoteStudentsRequest request, CancellationToken ct = default)
    {
        if (!await db.AcademicYears.AnyAsync(y => y.Id == request.SourceAcademicYearId, ct))
            throw new DomainException("SOURCE_YEAR_NOT_FOUND", "Source academic year not found.", 404);
        if (!await db.AcademicYears.AnyAsync(y => y.Id == request.TargetAcademicYearId, ct))
            throw new DomainException("TARGET_YEAR_NOT_FOUND", "Target academic year not found.", 404);

        var studentIds = request.Items.Select(i => i.StudentId).Distinct().ToList();
        var sourceEnrollments = await db.StudentEnrollments
            .Where(e => e.AcademicYearId == request.SourceAcademicYearId && studentIds.Contains(e.StudentId))
            .ToDictionaryAsync(e => e.StudentId, ct);

        var targetSectionIds = request.Items.Where(i => i.TargetSectionId.HasValue).Select(i => i.TargetSectionId!.Value).Distinct().ToList();
        var targetSections = await db.Sections
            .Where(s => targetSectionIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, ct);

        int promoted = 0, detained = 0, graduated = 0, transferred = 0;

        foreach (var item in request.Items)
        {
            if (!sourceEnrollments.TryGetValue(item.StudentId, out var current))
                throw new DomainException("ENROLLMENT_NOT_FOUND", "One of the selected students has already been moved or is no longer active. Refresh the page and try again.", 404);

            current.Status = item.Outcome;

            switch (item.Outcome)
            {
                case EnrollmentStatus.Promoted:
                    promoted++;
                    break;
                case EnrollmentStatus.Detained:
                    detained++;
                    break;
                case EnrollmentStatus.Graduated:
                    graduated++;
                    continue;
                case EnrollmentStatus.Transferred:
                    transferred++;
                    continue;
            }

            if (!item.TargetSectionId.HasValue || !targetSections.TryGetValue(item.TargetSectionId.Value, out var targetSection))
                throw new DomainException("TARGET_SECTION_REQUIRED", "Select a target section for promoted/detained students.", 400);

            if (request.TargetAcademicYearId != request.SourceAcademicYearId)
            {
                var existsInTarget = await db.StudentEnrollments.AnyAsync(
                    e => e.StudentId == item.StudentId && e.AcademicYearId == request.TargetAcademicYearId, ct);
                if (!existsInTarget)
                {
                    db.StudentEnrollments.Add(new StudentEnrollment
                    {
                        StudentId = item.StudentId,
                        AcademicYearId = request.TargetAcademicYearId,
                        ClassRoomId = targetSection.ClassRoomId,
                        SectionId = targetSection.Id,
                        RollNumber = string.IsNullOrWhiteSpace(item.NewRollNumber) ? current.RollNumber : item.NewRollNumber.Trim(),
                        Status = EnrollmentStatus.Active
                    });
                }
            }
        }

        Audit("STUDENTS_PROMOTED", nameof(StudentEnrollment), request.TargetAcademicYearId.ToString(), null,
            new { request.SourceAcademicYearId, request.TargetAcademicYearId, promoted, detained, graduated, transferred });
        await db.SaveChangesAsync(ct);

        return new PromoteStudentsResult(request.Items.Count, promoted, detained, graduated, transferred);
    }

    private void Audit(string action, string entityType, string entityId, object? oldVal, object? newVal)
    {
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = currentUser.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OldValuesJson = oldVal is null ? null : JsonSerializer.Serialize(oldVal),
            NewValuesJson = newVal is null ? null : JsonSerializer.Serialize(newVal),
            IpAddress = currentUser.IpAddress,
            CorrelationId = currentUser.CorrelationId,
            OccurredAtUtc = clock.UtcNow
        });
    }
}
