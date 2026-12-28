using System.Text.Json;
using ClassDesk.Application.Common.Helpers;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Notices;

public sealed record NoticeTargetInput(NoticeTargetType TargetType, string? TargetValue = null);
public sealed record CreateNoticeRequest(string Title, string Body, bool IsPinned, IReadOnlyList<NoticeTargetInput> Targets);

public sealed record NoticeDto(
    Guid Id,
    string Title,
    string Body,
    bool IsPinned,
    DateTime PublishedAtUtc,
    string AuthorName,
    Guid? AttachmentId,
    string? AttachmentName,
    IReadOnlyList<NoticeTargetInput> Targets,
    int ReadCount,
    bool IsRead);

public sealed record CalendarEventDto(Guid Id, Guid AcademicYearId, string Title, string? Description, CalendarEventType Type, DateOnly StartDate, DateOnly EndDate);
public sealed record SaveCalendarEventRequest(Guid AcademicYearId, string Title, string? Description, CalendarEventType Type, DateOnly StartDate, DateOnly EndDate);

public sealed class CreateNoticeValidator : AbstractValidator<CreateNoticeRequest>
{
    public CreateNoticeValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(180);
        RuleFor(x => x.Body).NotEmpty().MaximumLength(5000).WithName("Message");
        RuleFor(x => x.Targets).NotEmpty().WithMessage("Choose who should see this notice.");
    }
}

public sealed class SaveCalendarEventValidator : AbstractValidator<SaveCalendarEventRequest>
{
    public SaveCalendarEventValidator()
    {
        RuleFor(x => x.AcademicYearId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(160);
        RuleFor(x => x.EndDate).GreaterThanOrEqualTo(x => x.StartDate).WithMessage("End date cannot be before start date.");
    }
}

public interface INoticeService
{
    Task<IReadOnlyList<NoticeDto>> ListAllAsync(CancellationToken ct = default);
    Task<IReadOnlyList<NoticeDto>> ListMyAsync(CancellationToken ct = default);
    Task<NoticeDto> CreateAsync(CreateNoticeRequest request, Stream? file, string? fileName, string? contentType, long fileLen, CancellationToken ct = default);
    Task MarkReadAsync(Guid noticeId, CancellationToken ct = default);
    Task DeleteAsync(Guid noticeId, CancellationToken ct = default);

    Task<IReadOnlyList<CalendarEventDto>> GetCalendarAsync(Guid? academicYearId = null, CancellationToken ct = default);
    Task<CalendarEventDto> CreateCalendarEventAsync(SaveCalendarEventRequest request, CancellationToken ct = default);
    Task DeleteCalendarEventAsync(Guid id, CancellationToken ct = default);
}

public sealed class NoticeService(
    IAppDbContext db,
    IFileStorageService fileStorage,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    INotificationSender notificationSender) : INoticeService
{
    public async Task<IReadOnlyList<NoticeDto>> ListAllAsync(CancellationToken ct = default)
    {
        var uid = currentUser.UserId;
        var notices = await db.Notices.AsNoTracking()
            .Include(n => n.AuthorUser)
            .Include(n => n.Attachment)
            .Include(n => n.Targets)
            .Include(n => n.Reads)
            .OrderByDescending(n => n.IsPinned)
            .ThenByDescending(n => n.PublishedAtUtc)
            .ToListAsync(ct);

        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var roles = currentUser.Roles;
            var activeYearId = await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);
            var scope = activeYearId.HasValue
                ? await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, activeYearId.Value, ct)
                : null;
            var secList = scope?.SectionIds.ToList() ?? [];
            var scopedStudentIds = activeYearId.HasValue && secList.Count > 0
                ? (await db.StudentEnrollments.AsNoTracking()
                    .Where(e => e.AcademicYearId == activeYearId.Value && secList.Contains(e.SectionId) && e.Status == EnrollmentStatus.Active)
                    .Select(e => e.StudentId.ToString()).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : [];
            var secStrings = scope?.SectionIds.Select(id => id.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
            var clsStrings = scope?.ClassRoomIds.Select(id => id.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];

            notices = notices.Where(n =>
                (uid.HasValue && n.AuthorUserId == uid.Value) ||
                n.Targets.Any(t =>
                    t.TargetType == NoticeTargetType.All ||
                    (t.TargetType == NoticeTargetType.Role && t.TargetValue != null && roles.Contains(t.TargetValue, StringComparer.OrdinalIgnoreCase)) ||
                    (t.TargetType == NoticeTargetType.Section && t.TargetValue != null && secStrings.Contains(t.TargetValue)) ||
                    (t.TargetType == NoticeTargetType.Class && t.TargetValue != null && clsStrings.Contains(t.TargetValue)) ||
                    (t.TargetType == NoticeTargetType.Student && t.TargetValue != null && scopedStudentIds.Contains(t.TargetValue)))).ToList();
        }

        return notices.Select(n => Map(n, uid)).ToList();
    }

    public async Task<IReadOnlyList<NoticeDto>> ListMyAsync(CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var roles = currentUser.Roles;

        var activeYearId = await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);
        var visibleStudentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visibleClassIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visibleSectionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid, ct);
        if (student is not null)
        {
            visibleStudentIds.Add(student.Id.ToString());
            if (activeYearId.HasValue)
            {
                var en = await db.StudentEnrollments.AsNoTracking()
                    .FirstOrDefaultAsync(e => e.StudentId == student.Id && e.AcademicYearId == activeYearId.Value && e.Status == EnrollmentStatus.Active, ct);
                if (en is not null)
                {
                    visibleClassIds.Add(en.ClassRoomId.ToString());
                    visibleSectionIds.Add(en.SectionId.ToString());
                }
            }
        }

        if (currentUser.IsInRole(RoleCodes.Parent))
        {
            var childIds = await db.ParentStudents.AsNoTracking()
                .Where(ps => ps.Parent.UserId == uid)
                .Select(ps => ps.StudentId).ToListAsync(ct);
            foreach (var cid in childIds) visibleStudentIds.Add(cid.ToString());
            if (activeYearId.HasValue && childIds.Count > 0)
            {
                var childEnrolls = await db.StudentEnrollments.AsNoTracking()
                    .Where(e => childIds.Contains(e.StudentId) && e.AcademicYearId == activeYearId.Value && e.Status == EnrollmentStatus.Active)
                    .Select(e => new { e.ClassRoomId, e.SectionId })
                    .ToListAsync(ct);
                foreach (var en in childEnrolls)
                {
                    visibleClassIds.Add(en.ClassRoomId.ToString());
                    visibleSectionIds.Add(en.SectionId.ToString());
                }
            }
        }

        var notices = await db.Notices.AsNoTracking()
            .Include(n => n.AuthorUser)
            .Include(n => n.Attachment)
            .Include(n => n.Targets)
            .Include(n => n.Reads)
            .OrderByDescending(n => n.IsPinned)
            .ThenByDescending(n => n.PublishedAtUtc)
            .ToListAsync(ct);

        return notices
            .Where(n => n.Targets.Any(t =>
                t.TargetType == NoticeTargetType.All ||
                (t.TargetType == NoticeTargetType.Role && t.TargetValue != null && roles.Contains(t.TargetValue, StringComparer.OrdinalIgnoreCase)) ||
                (t.TargetType == NoticeTargetType.Class && t.TargetValue != null && visibleClassIds.Contains(t.TargetValue)) ||
                (t.TargetType == NoticeTargetType.Section && t.TargetValue != null && visibleSectionIds.Contains(t.TargetValue)) ||
                (t.TargetType == NoticeTargetType.Student && t.TargetValue != null && visibleStudentIds.Contains(t.TargetValue))))
            .Select(n => Map(n, uid))
            .ToList();
    }

    public async Task<NoticeDto> CreateAsync(CreateNoticeRequest request, Stream? file, string? fileName, string? contentType, long fileLen, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);

        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var activeYearId = await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct)
                ?? throw new DomainException("TEACHER_NOTICE_SCOPE_DENIED", "There is no current academic year yet. Ask an admin to set one up.", 403);
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, activeYearId, ct);
            var secList = scope.SectionIds.ToList();

            foreach (var target in request.Targets)
            {
                switch (target.TargetType)
                {
                    case NoticeTargetType.All:
                        throw new DomainException("TEACHER_NOTICE_SCOPE_DENIED", "Only admins can send a notice to everyone. Choose one of your assigned classes or a student.", 403);
                    case NoticeTargetType.Role:
                        throw new DomainException("TEACHER_NOTICE_SCOPE_DENIED", "Teachers cannot broadcast notices to an entire role. Select an assigned section or student.", 403);
                    case NoticeTargetType.Section:
                        if (!Guid.TryParse(target.TargetValue, out var secId) || !scope.CanAccessSection(secId))
                            throw new DomainException("TEACHER_NOTICE_SCOPE_DENIED", "You can only post notices to your assigned or class-teacher sections.", 403);
                        break;
                    case NoticeTargetType.Class:
                        if (!Guid.TryParse(target.TargetValue, out var classId))
                            throw new DomainException("TEACHER_NOTICE_SCOPE_DENIED", "Invalid class target.", 403);
                        var allClassSections = await db.Sections.AsNoTracking().Where(s => s.ClassRoomId == classId).Select(s => s.Id).ToListAsync(ct);
                        if (allClassSections.Count == 0 || !allClassSections.All(id => scope.CanAccessSection(id)))
                            throw new DomainException("TEACHER_NOTICE_SCOPE_DENIED", "You can only target a whole class if you are assigned to all of its sections.", 403);
                        break;
                    case NoticeTargetType.Student:
                        if (!Guid.TryParse(target.TargetValue, out var studentId))
                            throw new DomainException("TEACHER_NOTICE_SCOPE_DENIED", "Invalid student target.", 403);
                        var inScope = await db.StudentEnrollments.AnyAsync(
                            e => e.StudentId == studentId && e.AcademicYearId == activeYearId && secList.Contains(e.SectionId) && e.Status == EnrollmentStatus.Active, ct);
                        if (!inScope)
                            throw new DomainException("TEACHER_NOTICE_SCOPE_DENIED", "You can only post notices to students in your assigned sections.", 403);
                        break;
                    default:
                        throw new DomainException("TEACHER_NOTICE_SCOPE_DENIED", "Unsupported notice target type.", 403);
                }
            }
        }

        Guid? attId = null;
        if (file is not null && fileLen > 0 && !string.IsNullOrWhiteSpace(fileName))
        {
            var att = await AttachmentHelper.SaveValidatedAttachmentAsync(db, fileStorage, file, fileName, contentType ?? "application/octet-stream", fileLen, uid, ct);
            attId = att.Id;
        }

        var notice = new Notice
        {
            AuthorUserId = uid,
            Title = request.Title.Trim(),
            Body = request.Body.Trim(),
            IsPinned = request.IsPinned,
            PublishedAtUtc = clock.UtcNow,
            AttachmentId = attId
        };
        foreach (var t in request.Targets)
        {
            notice.Targets.Add(new NoticeTarget { NoticeId = notice.Id, TargetType = t.TargetType, TargetValue = t.TargetValue?.Trim() });
        }
        db.Notices.Add(notice);

        // Notify resolved recipient users
        var recipientIds = await ResolveRecipientUserIdsAsync(request.Targets, ct);
        foreach (var rid in recipientIds)
        {
            await notificationSender.SendAsync(rid, NotificationChannel.Push, notice.Title, notice.Body, dedupKey: $"notice:{notice.Id}:{rid}", ct: ct);
        }

        Audit("NOTICE_POSTED", nameof(Notice), notice.Id.ToString(), null, new { notice.Title, Recipients = recipientIds.Count });
        await db.SaveChangesAsync(ct);

        return (await ListAllAsync(ct)).First(n => n.Id == notice.Id);
    }

    public async Task MarkReadAsync(Guid noticeId, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var exists = await db.Notices.AnyAsync(n => n.Id == noticeId, ct);
        if (!exists) throw new DomainException("NOTICE_NOT_FOUND", "Notice not found.", 404);

        if (!await db.NoticeReads.AnyAsync(r => r.NoticeId == noticeId && r.UserId == uid, ct))
        {
            db.NoticeReads.Add(new NoticeRead { NoticeId = noticeId, UserId = uid, ReadAtUtc = clock.UtcNow });
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task DeleteAsync(Guid noticeId, CancellationToken ct = default)
    {
        var notice = await db.Notices.FirstOrDefaultAsync(n => n.Id == noticeId, ct)
            ?? throw new DomainException("NOTICE_NOT_FOUND", "Notice not found.", 404);
        if (TeacherScopeHelper.IsScopedTeacher(currentUser) && notice.AuthorUserId != currentUser.UserId)
            throw new DomainException("NOTICE_DELETE_DENIED", "You can only delete notices that you posted.", 403);
        db.Notices.Remove(notice);
        Audit("NOTICE_DELETED", nameof(Notice), noticeId.ToString(), new { notice.Title }, null);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<CalendarEventDto>> GetCalendarAsync(Guid? academicYearId = null, CancellationToken ct = default)
    {
        var yearId = academicYearId ?? await db.AcademicYears.Where(y => y.IsActive).Select(y => y.Id).FirstAsync(ct);
        return await db.CalendarEvents.AsNoTracking()
            .Where(e => e.AcademicYearId == yearId)
            .OrderBy(e => e.StartDate)
            .Select(e => new CalendarEventDto(e.Id, e.AcademicYearId, e.Title, e.Description, e.Type, e.StartDate, e.EndDate))
            .ToListAsync(ct);
    }

    public async Task<CalendarEventDto> CreateCalendarEventAsync(SaveCalendarEventRequest request, CancellationToken ct = default)
    {
        var ev = new CalendarEvent
        {
            AcademicYearId = request.AcademicYearId,
            Title = request.Title.Trim(),
            Description = request.Description?.Trim(),
            Type = request.Type,
            StartDate = request.StartDate,
            EndDate = request.EndDate
        };
        db.CalendarEvents.Add(ev);
        Audit("CALENDAR_EVENT_CREATED", nameof(CalendarEvent), ev.Id.ToString(), null, request);
        await db.SaveChangesAsync(ct);
        return new CalendarEventDto(ev.Id, ev.AcademicYearId, ev.Title, ev.Description, ev.Type, ev.StartDate, ev.EndDate);
    }

    public async Task DeleteCalendarEventAsync(Guid id, CancellationToken ct = default)
    {
        var ev = await db.CalendarEvents.FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new DomainException("EVENT_NOT_FOUND", "Calendar event not found.", 404);
        db.CalendarEvents.Remove(ev);
        await db.SaveChangesAsync(ct);
    }

    private async Task<HashSet<Guid>> ResolveRecipientUserIdsAsync(IReadOnlyList<NoticeTargetInput> targets, CancellationToken ct)
    {
        var result = new HashSet<Guid>();
        var activeYearId = await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);

        foreach (var t in targets)
        {
            switch (t.TargetType)
            {
                case NoticeTargetType.All:
                    foreach (var id in await db.Users.Where(u => u.IsActive).Select(u => u.Id).ToListAsync(ct)) result.Add(id);
                    return result;

                case NoticeTargetType.Role when !string.IsNullOrWhiteSpace(t.TargetValue):
                    var code = t.TargetValue.ToUpperInvariant();
                    foreach (var id in await db.UserRoles.Where(ur => ur.Role.Code == code).Select(ur => ur.UserId).ToListAsync(ct)) result.Add(id);
                    break;

                case NoticeTargetType.Class when Guid.TryParse(t.TargetValue, out var classId) && activeYearId.HasValue:
                    foreach (var id in await db.StudentEnrollments.Where(e => e.AcademicYearId == activeYearId.Value && e.ClassRoomId == classId && e.Status == EnrollmentStatus.Active).Select(e => e.Student.UserId).ToListAsync(ct)) result.Add(id);
                    break;

                case NoticeTargetType.Section when Guid.TryParse(t.TargetValue, out var secId) && activeYearId.HasValue:
                    foreach (var id in await db.StudentEnrollments.Where(e => e.AcademicYearId == activeYearId.Value && e.SectionId == secId && e.Status == EnrollmentStatus.Active).Select(e => e.Student.UserId).ToListAsync(ct)) result.Add(id);
                    break;

                case NoticeTargetType.Student when Guid.TryParse(t.TargetValue, out var stuId):
                    var uid = await db.Students.Where(s => s.Id == stuId).Select(s => (Guid?)s.UserId).FirstOrDefaultAsync(ct);
                    if (uid.HasValue) result.Add(uid.Value);
                    break;
            }
        }
        return result;
    }

    private static NoticeDto Map(Notice n, Guid? uid) =>
        new(n.Id, n.Title, n.Body, n.IsPinned, n.PublishedAtUtc, n.AuthorUser.FullName,
            n.AttachmentId, n.Attachment?.OriginalFileName,
            n.Targets.Select(t => new NoticeTargetInput(t.TargetType, t.TargetValue)).ToList(),
            n.Reads.Count,
            uid.HasValue && n.Reads.Any(r => r.UserId == uid.Value));

    private void Audit(string action, string entityType, string entityId, object? oldVal, object? newVal) =>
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
