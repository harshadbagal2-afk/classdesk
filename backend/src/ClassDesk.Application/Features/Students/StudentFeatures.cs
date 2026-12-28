using System.Security.Cryptography;
using System.Text.Json;
using ClassDesk.Application.Common.Helpers;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Domain.Entities.Academic;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Students;

public sealed record StudentParentDto(Guid ParentId, string FullName, string? Phone, string? Email, string? Relation, bool IsPrimaryContact);

public sealed record StudentEnrollmentHistoryDto(
    Guid Id,
    Guid AcademicYearId,
    string AcademicYearName,
    Guid ClassRoomId,
    string ClassRoomName,
    Guid SectionId,
    string SectionName,
    string RollNumber,
    EnrollmentStatus Status);

public sealed record StudentListItemDto(
    Guid Id,
    Guid UserId,
    string AdmissionNumber,
    string FullName,
    string? Email,
    string? Phone,
    Gender Gender,
    Guid? ClassRoomId,
    string? ClassRoomName,
    Guid? SectionId,
    string? SectionName,
    string? RollNumber,
    string? PrimaryParentName,
    string? PrimaryParentPhone,
    bool HasPhoto,
    bool IsActive);

public sealed record StudentDetailDto(
    Guid Id,
    Guid UserId,
    string AdmissionNumber,
    string FullName,
    string? Email,
    string? Phone,
    Gender Gender,
    DateOnly? DateOfBirth,
    string? Address,
    string? EmergencyContact,
    DateOnly AdmittedOn,
    bool HasPhoto,
    bool IsActive,
    bool MustChangePassword,
    IReadOnlyList<StudentEnrollmentHistoryDto> Enrollments,
    IReadOnlyList<StudentParentDto> Parents);

public sealed record StudentQueryParams(
    string? Search = null,
    Guid? AcademicYearId = null,
    Guid? ClassRoomId = null,
    Guid? SectionId = null,
    bool? IsActive = null,
    string? SortBy = "name",
    string? SortDir = "asc",
    int Page = 1,
    int PageSize = 20);

public sealed record SaveStudentRequest(
    string? AdmissionNumber,
    string FullName,
    string? Email,
    string? Phone,
    string? TemporaryPassword,
    Gender Gender,
    DateOnly? DateOfBirth,
    string? Address,
    string? EmergencyContact,
    Guid AcademicYearId,
    Guid SectionId,
    string RollNumber,
    string? ParentName = null,
    string? ParentPhone = null,
    string? ParentEmail = null,
    string? ParentRelation = null);

public sealed record UpdateStudentStatusRequest(bool IsActive);

public sealed record ImportErrorRow(int RowNumber, string Field, string Message);
public sealed record StudentImportResult(int TotalRows, int ImportedCount, int FailedCount, bool DryRun, IReadOnlyList<ImportErrorRow> Errors);

public sealed class SaveStudentValidator : AbstractValidator<SaveStudentRequest>
{
    public SaveStudentValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.AcademicYearId).NotEmpty();
        RuleFor(x => x.SectionId).NotEmpty();
        RuleFor(x => x.RollNumber).NotEmpty().MaximumLength(30);
        When(x => !string.IsNullOrWhiteSpace(x.Email), () => RuleFor(x => x.Email!).EmailAddress().MaximumLength(200));
        When(x => !string.IsNullOrWhiteSpace(x.ParentEmail), () => RuleFor(x => x.ParentEmail!).EmailAddress().MaximumLength(200));
    }
}

public interface IStudentService
{
    Task<PagedResult<StudentListItemDto>> ListAsync(StudentQueryParams query, CancellationToken ct = default);
    Task<StudentDetailDto> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<StudentDetailDto> CreateAsync(SaveStudentRequest request, CancellationToken ct = default);
    Task<StudentDetailDto> UpdateAsync(Guid id, SaveStudentRequest request, CancellationToken ct = default);
    Task<StudentDetailDto> SetStatusAsync(Guid id, bool isActive, CancellationToken ct = default);
    Task UploadPhotoAsync(Guid id, Stream content, string fileName, string contentType, long length, CancellationToken ct = default);
    Task<(Stream Content, string ContentType, string FileName)> GetPhotoAsync(Guid id, CancellationToken ct = default);
    byte[] GetImportTemplate();
    Task<StudentImportResult> ImportAsync(Stream stream, string fileName, Guid academicYearId, bool dryRun, CancellationToken ct = default);
    Task<byte[]> ExportAsync(StudentQueryParams query, CancellationToken ct = default);
}

public sealed class StudentService(
    IAppDbContext db,
    IPasswordHasher passwordHasher,
    IFileStorageService fileStorage,
    ISpreadsheetService spreadsheet,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IStudentService
{
    private static readonly string[] AllowedPhotoTypes = ["image/jpeg", "image/png", "image/webp"];
    private const long MaxPhotoBytes = 2 * 1024 * 1024; // 2 MB

    public async Task<PagedResult<StudentListItemDto>> ListAsync(StudentQueryParams query, CancellationToken ct = default)
    {
        var yearId = query.AcademicYearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);
        HashSet<Guid>? scopedSectionIds = null;
        if (TeacherScopeHelper.IsScopedTeacherExcludingAccountant(currentUser))
        {
            if (!yearId.HasValue)
                return new PagedResult<StudentListItemDto> { Items = [], Page = Math.Max(1, query.Page), PageSize = Math.Clamp(query.PageSize, 1, 100), TotalCount = 0 };
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId.Value, ct);
            scopedSectionIds = scope.SectionIds;
        }

        var q = BuildFilteredQuery(query, yearId, scopedSectionIds);

        var total = await q.CountAsync(ct);
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        q = (query.SortBy?.ToLowerInvariant(), query.SortDir?.ToLowerInvariant() == "desc") switch
        {
            ("admission", true) => q.OrderByDescending(s => s.AdmissionNumber),
            ("admission", false) => q.OrderBy(s => s.AdmissionNumber),
            ("name", true) => q.OrderByDescending(s => s.FullName),
            _ => q.OrderBy(s => s.FullName)
        };

        var students = await q
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s => new
            {
                s.Id,
                s.UserId,
                s.AdmissionNumber,
                s.FullName,
                s.User.Email,
                s.User.Phone,
                s.Gender,
                s.PhotoAttachmentId,
                s.IsActive,
                Enrollment = s.Enrollments
                    .Where(e => yearId == null || e.AcademicYearId == yearId)
                    .OrderByDescending(e => e.CreatedAtUtc)
                    .Select(e => new { e.ClassRoomId, ClassName = e.ClassRoom.Name, e.SectionId, SectionName = e.Section.Name, e.RollNumber })
                    .FirstOrDefault(),
                Parent = s.Parents
                    .OrderByDescending(p => p.IsPrimaryContact)
                    .Select(p => new { p.Parent.FullName, p.Parent.User.Phone })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        var items = students.Select(s => new StudentListItemDto(
            s.Id, s.UserId, s.AdmissionNumber, s.FullName, s.Email, s.Phone, s.Gender,
            s.Enrollment?.ClassRoomId, s.Enrollment?.ClassName,
            s.Enrollment?.SectionId, s.Enrollment?.SectionName, s.Enrollment?.RollNumber,
            s.Parent?.FullName, s.Parent?.Phone,
            s.PhotoAttachmentId.HasValue, s.IsActive)).ToList();

        return new PagedResult<StudentListItemDto> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public async Task<StudentDetailDto> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var s = await db.Students.AsNoTracking()
            .Include(x => x.User)
            .Include(x => x.Enrollments).ThenInclude(e => e.AcademicYear)
            .Include(x => x.Enrollments).ThenInclude(e => e.ClassRoom)
            .Include(x => x.Enrollments).ThenInclude(e => e.Section)
            .Include(x => x.Parents).ThenInclude(p => p.Parent).ThenInclude(p => p.User)
            .FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student not found.", 404);

        await EnsureTeacherCanAccessStudentAsync(s.Id, ct);

        return new StudentDetailDto(
            s.Id, s.UserId, s.AdmissionNumber, s.FullName, s.User.Email, s.User.Phone,
            s.Gender, s.DateOfBirth, s.Address, s.EmergencyContact, s.AdmittedOn,
            s.PhotoAttachmentId.HasValue, s.IsActive, s.User.MustChangePassword,
            s.Enrollments.OrderByDescending(e => e.AcademicYear.StartDate)
                .Select(e => new StudentEnrollmentHistoryDto(
                    e.Id, e.AcademicYearId, e.AcademicYear.Name, e.ClassRoomId, e.ClassRoom.Name,
                    e.SectionId, e.Section.Name, e.RollNumber, e.Status)).ToList(),
            s.Parents.OrderByDescending(p => p.IsPrimaryContact)
                .Select(p => new StudentParentDto(
                    p.ParentId, p.Parent.FullName, p.Parent.User.Phone, p.Parent.User.Email,
                    p.Parent.Relation, p.IsPrimaryContact)).ToList());
    }

    public async Task<StudentDetailDto> CreateAsync(SaveStudentRequest request, CancellationToken ct = default)
    {
        var section = await db.Sections.Include(s => s.ClassRoom).FirstOrDefaultAsync(s => s.Id == request.SectionId, ct)
            ?? throw new DomainException("SECTION_NOT_FOUND", "Selected section not found.", 404);

        var email = NormalizeEmail(request.Email);
        var phone = NormalizePhone(request.Phone);
        if (email is null && phone is null)
            throw new DomainException("CONTACT_REQUIRED", "Provide at least an email address or phone number for student login.", 400);

        if (email is not null && await db.Users.AnyAsync(u => u.Email == email, ct))
            throw new DomainException("USER_EMAIL_EXISTS", $"Email '{email}' is already registered.", 409);
        if (phone is not null && await db.Users.AnyAsync(u => u.Phone == phone, ct))
            throw new DomainException("USER_PHONE_EXISTS", $"Phone '{phone}' is already registered.", 409);

        var roll = request.RollNumber.Trim();
        var rollTaken = await db.StudentEnrollments.AnyAsync(
            e => e.AcademicYearId == request.AcademicYearId && e.SectionId == request.SectionId && e.RollNumber == roll, ct);
        if (rollTaken)
            throw new DomainException("ROLL_NUMBER_EXISTS", $"Roll number '{roll}' is already assigned in this section.", 409);

        var admissionNo = string.IsNullOrWhiteSpace(request.AdmissionNumber)
            ? await NextSequenceAsync("ADMISSION", "ADM-2026-", ct)
            : request.AdmissionNumber.Trim().ToUpperInvariant();

        if (await db.Students.AnyAsync(s => s.AdmissionNumber == admissionNo, ct))
            throw new DomainException("ADMISSION_EXISTS", $"Admission number '{admissionNo}' already exists.", 409);

        var studentRole = await db.Roles.FirstAsync(r => r.Code == RoleCodes.Student, ct);
        var tempPassword = string.IsNullOrWhiteSpace(request.TemporaryPassword) ? "Student@123" : request.TemporaryPassword;

        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = email,
            Phone = phone,
            PasswordHash = passwordHasher.Hash(tempPassword),
            MustChangePassword = true,
            IsActive = true
        };
        user.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = studentRole.Id, AssignedAtUtc = clock.UtcNow });
        db.Users.Add(user);

        var student = new Student
        {
            UserId = user.Id,
            AdmissionNumber = admissionNo,
            FullName = request.FullName.Trim(),
            Gender = request.Gender,
            DateOfBirth = request.DateOfBirth,
            Address = request.Address?.Trim(),
            EmergencyContact = NormalizePhone(request.EmergencyContact),
            AdmittedOn = DateOnly.FromDateTime(clock.UtcNow),
            IsActive = true
        };
        db.Students.Add(student);

        db.StudentEnrollments.Add(new StudentEnrollment
        {
            StudentId = student.Id,
            AcademicYearId = request.AcademicYearId,
            ClassRoomId = section.ClassRoomId,
            SectionId = section.Id,
            RollNumber = roll,
            Status = EnrollmentStatus.Active
        });

        await LinkOrCreateParentAsync(student, request.ParentName, request.ParentPhone, request.ParentEmail, request.ParentRelation, ct);

        Audit("STUDENT_CREATED", nameof(Student), student.Id.ToString(), null,
            new { student.AdmissionNumber, student.FullName, Section = $"{section.ClassRoom.Name} {section.Name}", roll });
        await db.SaveChangesAsync(ct);

        return await GetByIdAsync(student.Id, ct);
    }

    public async Task<StudentDetailDto> UpdateAsync(Guid id, SaveStudentRequest request, CancellationToken ct = default)
    {
        var student = await db.Students
            .Include(s => s.User)
            .Include(s => s.Enrollments)
            .FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student not found.", 404);

        var section = await db.Sections.FirstOrDefaultAsync(s => s.Id == request.SectionId, ct)
            ?? throw new DomainException("SECTION_NOT_FOUND", "Selected section not found.", 404);

        var email = NormalizeEmail(request.Email);
        var phone = NormalizePhone(request.Phone);
        if (email is not null && await db.Users.AnyAsync(u => u.Id != student.UserId && u.Email == email, ct))
            throw new DomainException("USER_EMAIL_EXISTS", $"Email '{email}' is already registered.", 409);
        if (phone is not null && await db.Users.AnyAsync(u => u.Id != student.UserId && u.Phone == phone, ct))
            throw new DomainException("USER_PHONE_EXISTS", $"Phone '{phone}' is already registered.", 409);

        var old = new { student.FullName, student.User.Email, student.User.Phone, student.Address };

        student.FullName = request.FullName.Trim();
        student.Gender = request.Gender;
        student.DateOfBirth = request.DateOfBirth;
        student.Address = request.Address?.Trim();
        student.EmergencyContact = NormalizePhone(request.EmergencyContact);
        student.User.FullName = student.FullName;
        student.User.Email = email;
        student.User.Phone = phone;

        var roll = request.RollNumber.Trim();
        var dupRoll = await db.StudentEnrollments.AnyAsync(e =>
            e.StudentId != id &&
            e.AcademicYearId == request.AcademicYearId &&
            e.SectionId == request.SectionId &&
            e.RollNumber == roll, ct);
        if (dupRoll)
            throw new DomainException("ROLL_NUMBER_EXISTS", $"Roll number '{roll}' is already assigned in this section.", 409);

        var enrollment = student.Enrollments.FirstOrDefault(e => e.AcademicYearId == request.AcademicYearId);
        if (enrollment is null)
        {
            db.StudentEnrollments.Add(new StudentEnrollment
            {
                StudentId = student.Id,
                AcademicYearId = request.AcademicYearId,
                ClassRoomId = section.ClassRoomId,
                SectionId = section.Id,
                RollNumber = roll,
                Status = EnrollmentStatus.Active
            });
        }
        else
        {
            enrollment.ClassRoomId = section.ClassRoomId;
            enrollment.SectionId = section.Id;
            enrollment.RollNumber = roll;
        }

        if (!string.IsNullOrWhiteSpace(request.ParentName))
            await LinkOrCreateParentAsync(student, request.ParentName, request.ParentPhone, request.ParentEmail, request.ParentRelation, ct);

        Audit("STUDENT_UPDATED", nameof(Student), student.Id.ToString(), old, new { student.FullName, email, phone, roll });
        await db.SaveChangesAsync(ct);

        return await GetByIdAsync(student.Id, ct);
    }

    public async Task<StudentDetailDto> SetStatusAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        var student = await db.Students.Include(s => s.User).FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student not found.", 404);

        var old = student.IsActive;
        student.IsActive = isActive;
        student.User.IsActive = isActive;

        Audit("STUDENT_STATUS_CHANGED", nameof(Student), student.Id.ToString(), new { isActive = old }, new { isActive });
        await db.SaveChangesAsync(ct);
        return await GetByIdAsync(id, ct);
    }

    public async Task UploadPhotoAsync(Guid id, Stream content, string fileName, string contentType, long length, CancellationToken ct = default)
    {
        if (length <= 0 || length > MaxPhotoBytes)
            throw new DomainException("INVALID_FILE_SIZE", "Photo must be between 1 byte and 2 MB.", 400);
        if (!AllowedPhotoTypes.Contains(contentType.ToLowerInvariant()))
            throw new DomainException("INVALID_FILE_TYPE", "Upload a JPEG, PNG, or WebP image.", 400);

        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student not found.", 404);

        await using var ms = new MemoryStream();
        await content.CopyToAsync(ms, ct);
        ms.Position = 0;
        var checksum = Convert.ToHexStringLower(SHA256.HashData(ms.ToArray()));
        ms.Position = 0;

        var storageKey = await fileStorage.SaveAsync(ms, fileName, contentType, ct);
        var attachment = new Attachment
        {
            OriginalFileName = Path.GetFileName(fileName),
            StorageKey = storageKey,
            ContentType = contentType,
            SizeBytes = length,
            ChecksumSha256 = checksum,
            UploadedByUserId = currentUser.UserId ?? student.UserId
        };
        db.Attachments.Add(attachment);
        student.PhotoAttachmentId = attachment.Id;

        Audit("STUDENT_PHOTO_UPLOADED", nameof(Student), student.Id.ToString(), null, new { attachment.OriginalFileName, attachment.SizeBytes });
        await db.SaveChangesAsync(ct);
    }

    public async Task<(Stream Content, string ContentType, string FileName)> GetPhotoAsync(Guid id, CancellationToken ct = default)
    {
        var student = await db.Students.AsNoTracking()
            .Include(s => s.PhotoAttachment)
            .FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new DomainException("STUDENT_NOT_FOUND", "Student not found.", 404);

        await EnsureTeacherCanAccessStudentAsync(student.Id, ct);

        if (student.PhotoAttachment is null)
            throw new DomainException("PHOTO_NOT_FOUND", "No photo uploaded for this student.", 404);

        var stream = await fileStorage.OpenReadAsync(student.PhotoAttachment.StorageKey, ct);
        return (stream, student.PhotoAttachment.ContentType, student.PhotoAttachment.OriginalFileName);
    }

    public byte[] GetImportTemplate() => spreadsheet.BuildStudentImportTemplate();

    public async Task<StudentImportResult> ImportAsync(Stream stream, string fileName, Guid academicYearId, bool dryRun, CancellationToken ct = default)
    {
        if (!await db.AcademicYears.AnyAsync(y => y.Id == academicYearId, ct))
            throw new DomainException("ACADEMIC_YEAR_NOT_FOUND", "Academic year not found.", 404);

        var rows = spreadsheet.ParseStudentImport(stream, fileName);
        if (rows.Count == 0)
            throw new DomainException("EMPTY_IMPORT", "The uploaded file contains no student rows.", 400);

        var sections = await db.Sections.Include(s => s.ClassRoom).ToListAsync(ct);
        var sectionLookup = sections.ToDictionary(
            s => $"{s.ClassRoom.Name.Trim().ToLowerInvariant()}|{s.Name.Trim().ToLowerInvariant()}",
            s => s);

        var existingEmails = (await db.Users.Where(u => u.Email != null).Select(u => u.Email!).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingPhones = (await db.Users.Where(u => u.Phone != null).Select(u => u.Phone!).ToListAsync(ct)).ToHashSet();
        var existingAdmissions = (await db.Students.Select(s => s.AdmissionNumber).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingRolls = (await db.StudentEnrollments
            .Where(e => e.AcademicYearId == academicYearId)
            .Select(e => new { e.SectionId, e.RollNumber })
            .ToListAsync(ct))
            .Select(x => $"{x.SectionId}|{x.RollNumber}".ToLowerInvariant())
            .ToHashSet();

        var studentRole = await db.Roles.FirstAsync(r => r.Code == RoleCodes.Student, ct);
        var defaultPasswordHash = passwordHasher.Hash("Student@123");

        var errors = new List<ImportErrorRow>();
        var imported = 0;

        foreach (var row in rows)
        {
            var rowErrors = new List<ImportErrorRow>();
            if (string.IsNullOrWhiteSpace(row.FullName))
                rowErrors.Add(new(row.RowNumber, "FullName", "Student name is required."));

            var email = NormalizeEmail(row.Email);
            var phone = NormalizePhone(row.Phone);
            if (email is null && phone is null)
                rowErrors.Add(new(row.RowNumber, "Email/Phone", "Provide at least an email or phone number."));
            // Each message says what is wrong and how to fix it (rows imported earlier in the file count as taken too).
            if (email is not null && existingEmails.Contains(email))
                rowErrors.Add(new(row.RowNumber, "Email", $"Email '{email}' is already used by another account or an earlier row."));
            if (phone is not null && existingPhones.Contains(phone))
                rowErrors.Add(new(row.RowNumber, "Phone", $"Phone '{phone}' is already used by another account or an earlier row."));

            var secKey = $"{row.ClassName.Trim().ToLowerInvariant()}|{row.SectionName.Trim().ToLowerInvariant()}";
            if (!sectionLookup.TryGetValue(secKey, out var section))
                rowErrors.Add(new(row.RowNumber, "Class/Section", $"Class '{row.ClassName}' with section '{row.SectionName}' was not found. Use the names exactly as set up in ClassDesk."));

            if (string.IsNullOrWhiteSpace(row.RollNumber))
                rowErrors.Add(new(row.RowNumber, "RollNumber", "Roll number is required."));
            else if (section is not null && existingRolls.Contains($"{section.Id}|{row.RollNumber.Trim()}".ToLowerInvariant()))
                rowErrors.Add(new(row.RowNumber, "RollNumber", $"Roll number '{row.RollNumber}' is already used in {section.ClassRoom.Name} {section.Name}."));

            var admNo = row.AdmissionNumber?.Trim().ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(admNo) && existingAdmissions.Contains(admNo))
                rowErrors.Add(new(row.RowNumber, "AdmissionNumber", $"Admission number '{admNo}' is already used by another student or an earlier row."));

            DateOnly? dob = null;
            if (!string.IsNullOrWhiteSpace(row.DateOfBirth))
            {
                if (DateOnly.TryParse(row.DateOfBirth, out var parsedDob)) dob = parsedDob;
                else rowErrors.Add(new(row.RowNumber, "DateOfBirth", "Date of birth must be written as YYYY-MM-DD, for example 2012-05-31."));
            }

            if (rowErrors.Count > 0)
            {
                errors.AddRange(rowErrors);
                continue;
            }

            var resolvedAdm = string.IsNullOrWhiteSpace(admNo)
                ? await NextSequenceAsync("ADMISSION", "ADM-2026-", ct)
                : admNo;

            if (email is not null) existingEmails.Add(email);
            if (phone is not null) existingPhones.Add(phone);
            existingAdmissions.Add(resolvedAdm);
            existingRolls.Add($"{section!.Id}|{row.RollNumber.Trim()}".ToLowerInvariant());

            imported++;
            if (dryRun) continue;

            var gender = Enum.TryParse<Gender>(row.Gender, ignoreCase: true, out var g) ? g : Gender.Unspecified;
            var user = new User
            {
                FullName = row.FullName.Trim(),
                Email = email,
                Phone = phone,
                PasswordHash = defaultPasswordHash,
                MustChangePassword = true,
                IsActive = true
            };
            user.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = studentRole.Id, AssignedAtUtc = clock.UtcNow });
            db.Users.Add(user);

            var student = new Student
            {
                UserId = user.Id,
                AdmissionNumber = resolvedAdm,
                FullName = row.FullName.Trim(),
                Gender = gender,
                DateOfBirth = dob,
                Address = row.Address?.Trim(),
                AdmittedOn = DateOnly.FromDateTime(clock.UtcNow),
                IsActive = true
            };
            db.Students.Add(student);

            db.StudentEnrollments.Add(new StudentEnrollment
            {
                StudentId = student.Id,
                AcademicYearId = academicYearId,
                ClassRoomId = section.ClassRoomId,
                SectionId = section.Id,
                RollNumber = row.RollNumber.Trim(),
                Status = EnrollmentStatus.Active
            });

            if (!string.IsNullOrWhiteSpace(row.ParentName))
                await LinkOrCreateParentAsync(student, row.ParentName, row.ParentPhone, row.ParentEmail, row.ParentRelation, ct);
        }

        if (!dryRun && imported > 0)
        {
            Audit("STUDENTS_BULK_IMPORTED", nameof(Student), academicYearId.ToString(), null,
                new { fileName, total = rows.Count, imported, failed = rows.Count - imported });
            await db.SaveChangesAsync(ct);
        }

        return new StudentImportResult(rows.Count, imported, rows.Count - imported, dryRun, errors);
    }

    public async Task<byte[]> ExportAsync(StudentQueryParams query, CancellationToken ct = default)
    {
        var yearId = query.AcademicYearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);
        HashSet<Guid>? scopedSectionIds = null;
        if (TeacherScopeHelper.IsScopedTeacherExcludingAccountant(currentUser) && yearId.HasValue)
            scopedSectionIds = (await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId.Value, ct)).SectionIds;

        var q = BuildFilteredQuery(query, yearId, scopedSectionIds);

        var rows = await q.OrderBy(s => s.FullName)
            .Select(s => new
            {
                s.AdmissionNumber,
                s.FullName,
                s.Gender,
                s.User.Email,
                s.User.Phone,
                s.IsActive,
                Enrollment = s.Enrollments
                    .Where(e => yearId == null || e.AcademicYearId == yearId)
                    .OrderByDescending(e => e.CreatedAtUtc)
                    .Select(e => new { e.RollNumber, ClassName = e.ClassRoom.Name, SectionName = e.Section.Name })
                    .FirstOrDefault(),
                Parent = s.Parents
                    .OrderByDescending(p => p.IsPrimaryContact)
                    .Select(p => new { p.Parent.FullName, p.Parent.User.Phone })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        var exportRows = rows.Select(r => new StudentExportRow(
            r.AdmissionNumber,
            r.Enrollment?.RollNumber ?? "",
            r.FullName,
            r.Enrollment?.ClassName ?? "",
            r.Enrollment?.SectionName ?? "",
            r.Gender.ToString(),
            r.Email,
            r.Phone,
            r.Parent?.FullName,
            r.Parent?.Phone,
            r.IsActive)).ToList();

        return spreadsheet.ExportStudents(exportRows);
    }

    private IQueryable<Student> BuildFilteredQuery(StudentQueryParams query, Guid? yearId, HashSet<Guid>? scopedSectionIds = null)
    {
        var q = db.Students.AsNoTracking()
            .Include(s => s.User)
            .Include(s => s.Enrollments)
            .AsQueryable();

        if (scopedSectionIds is not null)
        {
            var secList = scopedSectionIds.ToList();
            q = q.Where(s => s.Enrollments.Any(e => (yearId == null || e.AcademicYearId == yearId) && secList.Contains(e.SectionId)));
        }

        if (query.IsActive.HasValue)
            q = q.Where(s => s.IsActive == query.IsActive.Value);

        if (query.SectionId.HasValue)
            q = q.Where(s => s.Enrollments.Any(e => (yearId == null || e.AcademicYearId == yearId) && e.SectionId == query.SectionId.Value));
        else if (query.ClassRoomId.HasValue)
            q = q.Where(s => s.Enrollments.Any(e => (yearId == null || e.AcademicYearId == yearId) && e.ClassRoomId == query.ClassRoomId.Value));

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            q = q.Where(s =>
                s.FullName.ToLower().Contains(term) ||
                s.AdmissionNumber.ToLower().Contains(term) ||
                (s.User.Email != null && s.User.Email.ToLower().Contains(term)) ||
                (s.User.Phone != null && s.User.Phone.Contains(term)) ||
                s.Enrollments.Any(e => (yearId == null || e.AcademicYearId == yearId) && e.RollNumber.ToLower().Contains(term)));
        }

        return q;
    }

    private async Task LinkOrCreateParentAsync(Student student, string? parentName, string? parentPhone, string? parentEmail, string? relation, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(parentName)) return;
        var normPhone = NormalizePhone(parentPhone);
        var normEmail = NormalizeEmail(parentEmail);

        Parent? existing = null;
        if (normPhone is not null)
            existing = await db.Parents.Include(p => p.User).FirstOrDefaultAsync(p => p.User.Phone == normPhone, ct);
        if (existing is null && normEmail is not null)
            existing = await db.Parents.Include(p => p.User).FirstOrDefaultAsync(p => p.User.Email == normEmail, ct);

        if (existing is not null)
        {
            if (!await db.ParentStudents.AnyAsync(ps => ps.ParentId == existing.Id && ps.StudentId == student.Id, ct))
                db.ParentStudents.Add(new ParentStudent { ParentId = existing.Id, StudentId = student.Id, IsPrimaryContact = true });
            return;
        }

        if (normPhone is null && normEmail is null) return;

        var parentRole = await db.Roles.FirstAsync(r => r.Code == RoleCodes.Parent, ct);
        var parentUser = new User
        {
            FullName = parentName.Trim(),
            Email = normEmail,
            Phone = normPhone,
            PasswordHash = passwordHasher.Hash("Parent@123"),
            MustChangePassword = true,
            IsActive = true
        };
        parentUser.UserRoles.Add(new UserRole { UserId = parentUser.Id, RoleId = parentRole.Id, AssignedAtUtc = clock.UtcNow });
        db.Users.Add(parentUser);

        var parent = new Parent
        {
            UserId = parentUser.Id,
            FullName = parentName.Trim(),
            Relation = string.IsNullOrWhiteSpace(relation) ? "Parent" : relation.Trim()
        };
        db.Parents.Add(parent);
        db.ParentStudents.Add(new ParentStudent { ParentId = parent.Id, StudentId = student.Id, IsPrimaryContact = true });
    }

    private async Task<string> NextSequenceAsync(string key, string fallbackPrefix, CancellationToken ct)
    {
        var seq = await db.NumberSequences.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (seq is null)
        {
            seq = new NumberSequence { Key = key, Prefix = fallbackPrefix, NextValue = 1001 };
            db.NumberSequences.Add(seq);
        }
        var value = seq.NextValue++;
        return $"{seq.Prefix}{value}";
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

    private async Task EnsureTeacherCanAccessStudentAsync(Guid studentId, CancellationToken ct)
    {
        if (!TeacherScopeHelper.IsScopedTeacherExcludingAccountant(currentUser)) return;
        var activeYearId = await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);
        if (!activeYearId.HasValue)
            throw new DomainException("STUDENT_SCOPE_DENIED", "You can only access students in your assigned sections.", 403);

        var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, activeYearId.Value, ct);
        var secList = scope.SectionIds.ToList();
        var allowed = await db.StudentEnrollments.AnyAsync(
            e => e.StudentId == studentId && e.AcademicYearId == activeYearId.Value && secList.Contains(e.SectionId), ct);
        if (!allowed)
            throw new DomainException("STUDENT_SCOPE_DENIED", "You can only access students in your assigned sections.", 403);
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
