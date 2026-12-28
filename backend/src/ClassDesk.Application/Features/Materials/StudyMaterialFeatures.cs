using System.Text.Json;
using ClassDesk.Application.Common.Helpers;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Materials;

public sealed record StudyMaterialDto(
    Guid Id,
    Guid AcademicYearId,
    Guid SectionId,
    string ClassRoomName,
    string SectionName,
    Guid SubjectId,
    string SubjectName,
    string TeacherName,
    string Title,
    string? Description,
    StudyMaterialType Type,
    Guid? AttachmentId,
    string? AttachmentName,
    string? ExternalUrl,
    DateTime CreatedAtUtc,
    bool AllowDownload,
    long? AttachmentSizeBytes,
    string? AttachmentContentType);

public sealed record CreateStudyMaterialRequest(
    Guid AcademicYearId,
    Guid SectionId,
    Guid SubjectId,
    string Title,
    string? Description,
    StudyMaterialType Type,
    string? ExternalUrl,
    bool? AllowDownload = null);

/// <summary>
/// Signed links for one material file. Paths are relative to <c>/api/v1</c>.
/// <see cref="DownloadPath"/> is null when this user may only view the file inside the app.
/// </summary>
public sealed record MaterialAccessDto(
    string StreamPath,
    string? DownloadPath,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTime ExpiresAtUtc);

public sealed record MediaFileResult(Stream Content, string ContentType, string FileName, bool Inline);

public interface IStudyMaterialService
{
    Task<IReadOnlyList<StudyMaterialDto>> ListAsync(Guid? academicYearId = null, Guid? sectionId = null, Guid? subjectId = null, CancellationToken ct = default);
    Task<StudyMaterialDto> CreateAsync(CreateStudyMaterialRequest request, Stream? file, string? fileName, string? contentType, long fileLen, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);

    /// <summary>Checks the signed-in user may open the material and returns short-lived signed links.</summary>
    Task<MaterialAccessDto> GetAccessAsync(Guid id, CancellationToken ct = default);

    /// <summary>Opens a file for a signed media link (no sign-in; the signature is the permission).</summary>
    Task<MediaFileResult> OpenSignedMediaAsync(Guid attachmentId, string? mode, long exp, string? sig, CancellationToken ct = default);
}

public sealed class StudyMaterialService(
    IAppDbContext db,
    IFileStorageService fileStorage,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    IMediaUrlSigner mediaUrlSigner) : IStudyMaterialService
{
    /// <summary>How long a signed media link works (long enough to watch a full lecture).</summary>
    public static readonly TimeSpan MediaLinkLifetime = TimeSpan.FromHours(6);

    public async Task<IReadOnlyList<StudyMaterialDto>> ListAsync(Guid? academicYearId = null, Guid? sectionId = null, Guid? subjectId = null, CancellationToken ct = default)
    {
        var yearId = academicYearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => y.Id).FirstAsync(ct);
        var q = db.StudyMaterials.AsNoTracking()
            .Include(m => m.Section).ThenInclude(s => s.ClassRoom)
            .Include(m => m.Subject)
            .Include(m => m.Teacher)
            .Include(m => m.Attachment)
            .Where(m => m.AcademicYearId == yearId);

        if (currentUser.IsInRole(RoleCodes.Student) && !TeacherScopeHelper.IsAdmin(currentUser))
        {
            var mySecId = await db.StudentEnrollments
                .Where(e => e.Student.UserId == currentUser.UserId && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active)
                .Select(e => (Guid?)e.SectionId).FirstOrDefaultAsync(ct);
            if (!mySecId.HasValue) return [];
            q = q.Where(m => m.SectionId == mySecId.Value);
        }
        else if (currentUser.IsInRole(RoleCodes.Parent) && !TeacherScopeHelper.IsAdmin(currentUser) && !TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var childIds = await db.ParentStudents.Where(ps => ps.Parent.UserId == currentUser.UserId).Select(ps => ps.StudentId).ToListAsync(ct);
            var childSecIds = await db.StudentEnrollments
                .Where(e => childIds.Contains(e.StudentId) && e.AcademicYearId == yearId && e.Status == EnrollmentStatus.Active)
                .Select(e => e.SectionId).Distinct().ToListAsync(ct);
            if (childSecIds.Count == 0) return [];
            if (sectionId.HasValue && !childSecIds.Contains(sectionId.Value))
                throw new DomainException("MATERIAL_SCOPE_DENIED", "You can only view study materials for your linked children's sections.", 403);
            q = sectionId.HasValue ? q.Where(m => m.SectionId == sectionId.Value) : q.Where(m => childSecIds.Contains(m.SectionId));
        }
        else if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, yearId, ct);
            var secList = scope.SectionIds.ToList();
            if (sectionId.HasValue)
            {
                if (!scope.CanAccessSection(sectionId.Value))
                    throw new DomainException("MATERIAL_SCOPE_DENIED", "You can only view study materials for your assigned sections.", 403);
                q = q.Where(m => m.SectionId == sectionId.Value);
            }
            else
            {
                q = q.Where(m => m.TeacherId == scope.TeacherId || secList.Contains(m.SectionId));
            }
        }
        else if (sectionId.HasValue)
        {
            q = q.Where(m => m.SectionId == sectionId.Value);
        }

        if (subjectId.HasValue) q = q.Where(m => m.SubjectId == subjectId.Value);

        return await q.OrderByDescending(m => m.CreatedAtUtc)
            .Select(m => new StudyMaterialDto(
                m.Id, m.AcademicYearId, m.SectionId, m.Section.ClassRoom.Name, m.Section.Name,
                m.SubjectId, m.Subject.Name, m.Teacher.FullName,
                m.Title, m.Description, m.Type, m.AttachmentId, m.Attachment != null ? m.Attachment.OriginalFileName : null,
                m.ExternalUrl, m.CreatedAtUtc,
                m.AllowDownload,
                m.Attachment != null ? m.Attachment.SizeBytes : null,
                m.Attachment != null ? m.Attachment.ContentType : null))
            .ToListAsync(ct);
    }

    public async Task<StudyMaterialDto> CreateAsync(CreateStudyMaterialRequest request, Stream? file, string? fileName, string? contentType, long fileLen, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var teacher = await db.Teachers.FirstOrDefaultAsync(t => t.UserId == uid, ct);
        if (teacher is null)
        {
            if (currentUser.IsInRole(RoleCodes.Admin) || currentUser.IsInRole(RoleCodes.SuperAdmin))
                teacher = await db.Teachers.FirstAsync(ct);
            else
                throw new DomainException("TEACHER_REQUIRED", "Only teachers or admins can upload study material.", 403);
        }

        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, request.AcademicYearId, ct);
            if (!scope.CanTeachSubjectInSection(request.SectionId, request.SubjectId))
                throw new DomainException("MATERIAL_SCOPE_DENIED", "You can only upload study material for subjects and sections assigned to you.", 403);
        }

        var title = request.Title?.Trim() ?? string.Empty;
        if (title.Length == 0)
            throw new DomainException("MATERIAL_TITLE_REQUIRED", "Enter a title.", 400);
        if (title.Length > 200)
            throw new DomainException("MATERIAL_TITLE_TOO_LONG", "Keep the title under 200 characters.", 400);

        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        var externalUrl = NormalizeExternalUrl(request.ExternalUrl);
        var hasFile = file is not null && fileLen > 0 && !string.IsNullOrWhiteSpace(fileName);

        // The file decides the type: videos play in the app, PDFs open in the viewer, everything else downloads.
        var type = request.Type;
        if (hasFile)
        {
            if (AttachmentHelper.IsVideo(fileName)) type = StudyMaterialType.Video;
            else if (type != StudyMaterialType.Note) type = AttachmentHelper.IsPdf(fileName) ? StudyMaterialType.Pdf : StudyMaterialType.Document;
        }
        else
        {
            switch (type)
            {
                case StudyMaterialType.VideoLink:
                    if (externalUrl is null)
                        throw new DomainException("VIDEO_URL_REQUIRED", "Enter a valid video link URL.", 400);
                    break;
                case StudyMaterialType.Note:
                    if (description is null && externalUrl is null)
                        throw new DomainException("MATERIAL_NOTE_EMPTY", "Write the note text or attach a file.", 400);
                    break;
                default:
                    if (externalUrl is null)
                        throw new DomainException("MATERIAL_FILE_REQUIRED", "Choose a file to upload.", 400);
                    type = StudyMaterialType.VideoLink;
                    break;
            }
        }

        Guid? attId = null;
        if (hasFile)
        {
            var att = await AttachmentHelper.SaveStudyMaterialFileAsync(db, fileStorage, file!, fileName!, fileLen, uid, ct);
            attId = att.Id;
        }

        var entity = new StudyMaterial
        {
            AcademicYearId = request.AcademicYearId,
            SectionId = request.SectionId,
            SubjectId = request.SubjectId,
            TeacherId = teacher.Id,
            Title = title,
            Description = description,
            Type = type,
            AttachmentId = attId,
            ExternalUrl = externalUrl,
            // Default: documents downloadable, videos watch-only (teachers can change it).
            AllowDownload = request.AllowDownload ?? type != StudyMaterialType.Video
        };
        db.StudyMaterials.Add(entity);
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = uid, Action = "STUDY_MATERIAL_ADDED", EntityType = nameof(StudyMaterial),
            EntityId = entity.Id.ToString(), NewValuesJson = JsonSerializer.Serialize(new { entity.Title, Type = entity.Type.ToString(), entity.AllowDownload }),
            IpAddress = currentUser.IpAddress, CorrelationId = currentUser.CorrelationId, OccurredAtUtc = clock.UtcNow
        });
        await db.SaveChangesAsync(ct);

        return (await ListAsync(entity.AcademicYearId, entity.SectionId, entity.SubjectId, ct)).First(m => m.Id == entity.Id);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.StudyMaterials.FirstOrDefaultAsync(m => m.Id == id, ct)
            ?? throw new DomainException("MATERIAL_NOT_FOUND", "Study material not found.", 404);
        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, entity.AcademicYearId, ct);
            if (entity.TeacherId != scope.TeacherId && !scope.ClassTeacherSectionIds.Contains(entity.SectionId))
                throw new DomainException("MATERIAL_SCOPE_DENIED", "You can only delete your own or your class section's study material.", 403);
        }
        db.StudyMaterials.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task<MaterialAccessDto> GetAccessAsync(Guid id, CancellationToken ct = default)
    {
        if (currentUser.UserId is null) throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);

        var material = await db.StudyMaterials.AsNoTracking()
            .Include(m => m.Attachment)
            .FirstOrDefaultAsync(m => m.Id == id, ct)
            ?? throw new DomainException("MATERIAL_NOT_FOUND", "Study material not found.", 404);

        var (canView, isStaff) = await CheckViewAccessAsync(material, ct);
        if (!canView)
            throw new DomainException("MATERIAL_SCOPE_DENIED", "You don't have access to this study material.", 403);

        var att = material.Attachment;
        if (att is null || att.IsDeleted)
            throw new DomainException("MATERIAL_NO_FILE", "This study material has no file.", 404);

        var expires = clock.UtcNow.Add(MediaLinkLifetime);
        var canDownload = isStaff || material.AllowDownload;
        return new MaterialAccessDto(
            mediaUrlSigner.CreatePath(att.Id, download: false, expires),
            canDownload ? mediaUrlSigner.CreatePath(att.Id, download: true, expires) : null,
            att.OriginalFileName,
            AttachmentHelper.ContentTypeFor(att.OriginalFileName),
            att.SizeBytes,
            expires);
    }

    public async Task<MediaFileResult> OpenSignedMediaAsync(Guid attachmentId, string? mode, long exp, string? sig, CancellationToken ct = default)
    {
        if (!mediaUrlSigner.IsValid(attachmentId, mode, exp, sig, clock.UtcNow))
            throw new DomainException("MEDIA_LINK_EXPIRED", "This link has expired. Please open the study material again.", 403);

        // Signed links carry no sign-in (and so no tenant): bypass the tenant filter, check deletion by hand.
        var att = await db.Attachments.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == attachmentId && !a.IsDeleted, ct);
        var stillPublished = att is not null && await db.StudyMaterials.IgnoreQueryFilters()
            .AnyAsync(m => m.AttachmentId == attachmentId && !m.IsDeleted, ct);
        if (att is null || !stillPublished)
            throw new DomainException("MEDIA_NOT_FOUND", "This file is no longer available.", 404);

        var contentType = AttachmentHelper.ContentTypeFor(att.OriginalFileName);
        Stream stream;
        try
        {
            stream = await fileStorage.OpenReadAsync(att.StorageKey, ct);
        }
        catch (FileNotFoundException)
        {
            throw new DomainException("MEDIA_NOT_FOUND", "This file is no longer available.", 404);
        }
        var inline = mode == "i" && AttachmentHelper.CanShowInline(contentType);
        return new MediaFileResult(stream, contentType, att.OriginalFileName, inline);
    }

    /// <summary>Same visibility rules as <see cref="ListAsync"/>, for a single material.</summary>
    private async Task<(bool CanView, bool IsStaff)> CheckViewAccessAsync(StudyMaterial m, CancellationToken ct)
    {
        if (TeacherScopeHelper.IsAdmin(currentUser)) return (true, true);

        if (currentUser.IsInRole(RoleCodes.Student))
        {
            var enrolled = await db.StudentEnrollments.AnyAsync(e =>
                e.Student.UserId == currentUser.UserId && e.AcademicYearId == m.AcademicYearId &&
                e.SectionId == m.SectionId && e.Status == EnrollmentStatus.Active, ct);
            return (enrolled, false);
        }

        if (currentUser.IsInRole(RoleCodes.Parent) && !TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var childIds = await db.ParentStudents.Where(ps => ps.Parent.UserId == currentUser.UserId).Select(ps => ps.StudentId).ToListAsync(ct);
            var linked = childIds.Count > 0 && await db.StudentEnrollments.AnyAsync(e =>
                childIds.Contains(e.StudentId) && e.AcademicYearId == m.AcademicYearId &&
                e.SectionId == m.SectionId && e.Status == EnrollmentStatus.Active, ct);
            return (linked, false);
        }

        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, m.AcademicYearId, ct);
            return (m.TeacherId == scope.TeacherId || scope.CanAccessSection(m.SectionId), true);
        }

        // Other staff roles (e.g. accountant) see the full list, as in ListAsync.
        return (true, true);
    }

    /// <summary>Links must be absolute http(s) URLs — anything else (javascript:, data:…) is rejected.</summary>
    private static string? NormalizeExternalUrl(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var value = raw.Trim();
        if (value.Length > 1000 ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrEmpty(uri.Host))
        {
            throw new DomainException("INVALID_LINK", "Enter a valid link starting with http:// or https://.", 400);
        }
        return uri.AbsoluteUri;
    }
}
