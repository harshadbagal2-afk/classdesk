using System.Text.Json;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Teachers;

public sealed record TeacherListItemDto(
    Guid Id,
    Guid UserId,
    string EmployeeCode,
    string FullName,
    string? Email,
    string? Phone,
    string? Qualification,
    DateOnly JoinedOn,
    int AssignedSubjectsCount,
    IReadOnlyList<string> ClassTeacherOf,
    bool IsActive);

public sealed record SaveTeacherRequest(
    string? EmployeeCode,
    string FullName,
    string? Email,
    string? Phone,
    string? TemporaryPassword,
    string? Qualification,
    DateOnly JoinedOn);

public sealed record TeacherQueryParams(
    string? Search = null,
    bool? IsActive = null,
    int Page = 1,
    int PageSize = 20);

public sealed class SaveTeacherValidator : AbstractValidator<SaveTeacherRequest>
{
    public SaveTeacherValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Email) || !string.IsNullOrWhiteSpace(x.Phone))
            .WithMessage("Provide at least an email or phone number.");
        When(x => !string.IsNullOrWhiteSpace(x.Email), () => RuleFor(x => x.Email!).EmailAddress().MaximumLength(200));
    }
}

public interface ITeacherService
{
    Task<PagedResult<TeacherListItemDto>> ListAsync(TeacherQueryParams query, CancellationToken ct = default);
    Task<TeacherListItemDto> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<TeacherListItemDto> CreateAsync(SaveTeacherRequest request, CancellationToken ct = default);
    Task<TeacherListItemDto> UpdateAsync(Guid id, SaveTeacherRequest request, CancellationToken ct = default);
    Task<TeacherListItemDto> SetStatusAsync(Guid id, bool isActive, CancellationToken ct = default);
    Task<byte[]> ExportAsync(TeacherQueryParams query, CancellationToken ct = default);
}

public sealed class TeacherService(
    IAppDbContext db,
    IPasswordHasher passwordHasher,
    ISpreadsheetService spreadsheet,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ITeacherService
{
    public async Task<PagedResult<TeacherListItemDto>> ListAsync(TeacherQueryParams query, CancellationToken ct = default)
    {
        var q = db.Teachers.AsNoTracking().Include(t => t.User).AsQueryable();
        if (query.IsActive.HasValue) q = q.Where(t => t.IsActive == query.IsActive.Value);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            q = q.Where(t =>
                t.FullName.ToLower().Contains(term) ||
                t.EmployeeCode.ToLower().Contains(term) ||
                (t.User.Email != null && t.User.Email.ToLower().Contains(term)) ||
                (t.User.Phone != null && t.User.Phone.Contains(term)));
        }

        var total = await q.CountAsync(ct);
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var teachers = await q.OrderBy(t => t.FullName)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        var items = await MapTeachersAsync(teachers, ct);
        return new PagedResult<TeacherListItemDto> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public async Task<TeacherListItemDto> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var teacher = await db.Teachers.AsNoTracking().Include(t => t.User).FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new DomainException("TEACHER_NOT_FOUND", "Teacher not found.", 404);
        return (await MapTeachersAsync([teacher], ct))[0];
    }

    public async Task<TeacherListItemDto> CreateAsync(SaveTeacherRequest request, CancellationToken ct = default)
    {
        var email = NormalizeEmail(request.Email);
        var phone = NormalizePhone(request.Phone);
        if (email is not null && await db.Users.AnyAsync(u => u.Email == email, ct))
            throw new DomainException("USER_EMAIL_EXISTS", $"Email '{email}' is already registered.", 409);
        if (phone is not null && await db.Users.AnyAsync(u => u.Phone == phone, ct))
            throw new DomainException("USER_PHONE_EXISTS", $"Phone '{phone}' is already registered.", 409);

        var empCode = string.IsNullOrWhiteSpace(request.EmployeeCode)
            ? $"EMP-{await db.Teachers.CountAsync(ct) + 1:D3}"
            : request.EmployeeCode.Trim().ToUpperInvariant();
        if (await db.Teachers.AnyAsync(t => t.EmployeeCode == empCode, ct))
            throw new DomainException("EMPLOYEE_CODE_EXISTS", $"Employee code '{empCode}' already exists.", 409);

        var teacherRole = await db.Roles.FirstAsync(r => r.Code == RoleCodes.Teacher, ct);
        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = email,
            Phone = phone,
            PasswordHash = passwordHasher.Hash(string.IsNullOrWhiteSpace(request.TemporaryPassword) ? "Teacher@123" : request.TemporaryPassword),
            MustChangePassword = true,
            IsActive = true
        };
        user.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = teacherRole.Id, AssignedAtUtc = clock.UtcNow });
        db.Users.Add(user);

        var teacher = new Teacher
        {
            UserId = user.Id,
            EmployeeCode = empCode,
            FullName = request.FullName.Trim(),
            Qualification = request.Qualification?.Trim(),
            JoinedOn = request.JoinedOn,
            IsActive = true
        };
        db.Teachers.Add(teacher);
        Audit("TEACHER_CREATED", nameof(Teacher), teacher.Id.ToString(), null, new { teacher.EmployeeCode, teacher.FullName, email, phone });
        await db.SaveChangesAsync(ct);

        return await GetByIdAsync(teacher.Id, ct);
    }

    public async Task<TeacherListItemDto> UpdateAsync(Guid id, SaveTeacherRequest request, CancellationToken ct = default)
    {
        var teacher = await db.Teachers.Include(t => t.User).FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new DomainException("TEACHER_NOT_FOUND", "Teacher not found.", 404);

        var email = NormalizeEmail(request.Email);
        var phone = NormalizePhone(request.Phone);
        if (email is not null && await db.Users.AnyAsync(u => u.Id != teacher.UserId && u.Email == email, ct))
            throw new DomainException("USER_EMAIL_EXISTS", $"Email '{email}' is already registered.", 409);
        if (phone is not null && await db.Users.AnyAsync(u => u.Id != teacher.UserId && u.Phone == phone, ct))
            throw new DomainException("USER_PHONE_EXISTS", $"Phone '{phone}' is already registered.", 409);

        var old = new { teacher.FullName, teacher.Qualification, teacher.User.Email, teacher.User.Phone };
        teacher.FullName = request.FullName.Trim();
        teacher.Qualification = request.Qualification?.Trim();
        teacher.JoinedOn = request.JoinedOn;
        teacher.User.FullName = teacher.FullName;
        teacher.User.Email = email;
        teacher.User.Phone = phone;

        Audit("TEACHER_UPDATED", nameof(Teacher), teacher.Id.ToString(), old, new { teacher.FullName, teacher.Qualification, email, phone });
        await db.SaveChangesAsync(ct);

        return await GetByIdAsync(id, ct);
    }

    public async Task<TeacherListItemDto> SetStatusAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        var teacher = await db.Teachers.Include(t => t.User).FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new DomainException("TEACHER_NOT_FOUND", "Teacher not found.", 404);
        var old = teacher.IsActive;
        teacher.IsActive = isActive;
        teacher.User.IsActive = isActive;
        Audit("TEACHER_STATUS_CHANGED", nameof(Teacher), teacher.Id.ToString(), new { isActive = old }, new { isActive });
        await db.SaveChangesAsync(ct);
        return await GetByIdAsync(id, ct);
    }

    public async Task<byte[]> ExportAsync(TeacherQueryParams query, CancellationToken ct = default)
    {
        var list = await ListAsync(query with { Page = 1, PageSize = 1000 }, ct);
        return spreadsheet.ExportTeachers(list.Items.Select(t => new TeacherExportRow(
            t.EmployeeCode, t.FullName, t.Email, t.Phone, t.Qualification, t.JoinedOn, t.AssignedSubjectsCount, t.IsActive)).ToList());
    }

    private async Task<List<TeacherListItemDto>> MapTeachersAsync(IReadOnlyList<Teacher> teachers, CancellationToken ct)
    {
        var ids = teachers.Select(t => t.Id).ToList();
        var activeYearId = await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);

        var assignCounts = activeYearId.HasValue
            ? await db.TeacherSubjectAssignments.AsNoTracking()
                .Where(a => a.AcademicYearId == activeYearId.Value && ids.Contains(a.TeacherId))
                .GroupBy(a => a.TeacherId)
                .Select(g => new { TeacherId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.TeacherId, x => x.Count, ct)
            : new Dictionary<Guid, int>();

        var classTeacherSections = await db.Sections.AsNoTracking()
            .Include(s => s.ClassRoom)
            .Where(s => s.ClassTeacherId.HasValue && ids.Contains(s.ClassTeacherId.Value))
            .Select(s => new { TeacherId = s.ClassTeacherId!.Value, Label = s.ClassRoom.Name + " " + s.Name })
            .ToListAsync(ct);

        return teachers.Select(t => new TeacherListItemDto(
            t.Id, t.UserId, t.EmployeeCode, t.FullName, t.User.Email, t.User.Phone,
            t.Qualification, t.JoinedOn,
            assignCounts.GetValueOrDefault(t.Id, 0),
            classTeacherSections.Where(x => x.TeacherId == t.Id).Select(x => x.Label).ToList(),
            t.IsActive)).ToList();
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

    private static string? NormalizeEmail(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(c => char.IsDigit(c) || c == '+').ToArray());
        return string.IsNullOrEmpty(digits) ? null : digits;
    }
}
