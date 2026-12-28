using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Common.Helpers;

public sealed record TeacherScope(
    Guid TeacherId,
    HashSet<Guid> ClassTeacherSectionIds,
    HashSet<Guid> SectionIds,
    HashSet<Guid> ClassRoomIds,
    HashSet<(Guid SectionId, Guid SubjectId)> SectionSubjectPairs)
{
    public bool CanAccessSection(Guid sectionId) => SectionIds.Contains(sectionId);
    public bool CanAccessClass(Guid classRoomId) => ClassRoomIds.Contains(classRoomId);
    public bool CanTeachSubjectInSection(Guid sectionId, Guid subjectId) =>
        ClassTeacherSectionIds.Contains(sectionId) || SectionSubjectPairs.Contains((sectionId, subjectId));
}

public static class TeacherScopeHelper
{
    public static bool IsAdmin(ICurrentUser user) =>
        user.IsInRole(RoleCodes.SuperAdmin) || user.IsInRole(RoleCodes.Admin);

    /// <summary>True when caller is a Teacher without Admin/SuperAdmin privilege.</summary>
    public static bool IsScopedTeacher(ICurrentUser user) =>
        user.IsInRole(RoleCodes.Teacher) && !IsAdmin(user);

    public static bool IsScopedTeacherExcludingAccountant(ICurrentUser user) =>
        user.IsInRole(RoleCodes.Teacher) && !IsAdmin(user) && !user.IsInRole(RoleCodes.Accountant);

    public static async Task<TeacherScope> GetRequiredScopeAsync(
        IAppDbContext db,
        ICurrentUser currentUser,
        Guid academicYearId,
        CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var teacher = await db.Teachers.AsNoTracking().FirstOrDefaultAsync(t => t.UserId == uid && t.IsActive, ct)
            ?? throw new DomainException("TEACHER_PROFILE_REQUIRED", "Active teacher profile is required.", 403);

        var classTeacherSecs = await db.Sections.AsNoTracking()
            .Where(s => s.ClassTeacherId == teacher.Id)
            .Select(s => new { s.Id, s.ClassRoomId })
            .ToListAsync(ct);

        var assignments = await db.TeacherSubjectAssignments.AsNoTracking()
            .Where(a => a.TeacherId == teacher.Id && a.AcademicYearId == academicYearId)
            .Select(a => new { a.SectionId, a.Section.ClassRoomId, a.ClassSubject.SubjectId })
            .ToListAsync(ct);

        var ctSet = classTeacherSecs.Select(x => x.Id).ToHashSet();
        var secSet = ctSet.Concat(assignments.Select(x => x.SectionId)).ToHashSet();
        var clsSet = classTeacherSecs.Select(x => x.ClassRoomId).Concat(assignments.Select(x => x.ClassRoomId)).ToHashSet();
        var pairSet = assignments.Select(x => (x.SectionId, x.SubjectId)).ToHashSet();

        return new TeacherScope(teacher.Id, ctSet, secSet, clsSet, pairSet);
    }
}
