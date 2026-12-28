using System.Text.Json;
using ClassDesk.Application.Common.Helpers;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Entities.Operations;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Leaves;

public sealed record LeaveRequestDto(
    Guid Id,
    Guid StudentId,
    string StudentName,
    string ClassRoomName,
    string SectionName,
    DateOnly FromDate,
    DateOnly ToDate,
    string Reason,
    LeaveRequestStatus Status,
    string RequestedByName,
    string? ReviewedByName,
    DateTime? ReviewedAtUtc,
    string? ReviewNote,
    DateTime CreatedAtUtc);

public sealed record CreateLeaveRequest(Guid? StudentId, DateOnly FromDate, DateOnly ToDate, string Reason);
public sealed record ReviewLeaveRequest(bool Approve, string? ReviewNote = null);

public sealed class CreateLeaveValidator : AbstractValidator<CreateLeaveRequest>
{
    public CreateLeaveValidator()
    {
        RuleFor(x => x.ToDate).GreaterThanOrEqualTo(x => x.FromDate).WithMessage("End date cannot be before start date.");
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public interface ILeaveService
{
    Task<IReadOnlyList<LeaveRequestDto>> ListAsync(LeaveRequestStatus? status = null, CancellationToken ct = default);
    Task<LeaveRequestDto> CreateAsync(CreateLeaveRequest request, CancellationToken ct = default);
    Task<LeaveRequestDto> ReviewAsync(Guid id, ReviewLeaveRequest request, CancellationToken ct = default);
}

public sealed class LeaveService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    INotificationSender notificationSender) : ILeaveService
{
    public async Task<IReadOnlyList<LeaveRequestDto>> ListAsync(LeaveRequestStatus? status = null, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var activeYearId = await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);

        var q = db.LeaveRequests.AsNoTracking()
            .Include(l => l.Student).ThenInclude(s => s.Enrollments).ThenInclude(e => e.ClassRoom)
            .Include(l => l.Student).ThenInclude(s => s.Enrollments).ThenInclude(e => e.Section)
            .Include(l => l.RequestedByUser)
            .Include(l => l.ReviewedByUser)
            .AsQueryable();

        if (status.HasValue) q = q.Where(l => l.Status == status.Value);

        if (currentUser.IsInRole(RoleCodes.Student) && !TeacherScopeHelper.IsAdmin(currentUser))
        {
            q = q.Where(l => l.Student.UserId == uid);
        }
        else if (currentUser.IsInRole(RoleCodes.Parent) && !TeacherScopeHelper.IsAdmin(currentUser))
        {
            var childIds = await db.ParentStudents.Where(ps => ps.Parent.UserId == uid).Select(ps => ps.StudentId).ToListAsync(ct);
            q = q.Where(l => childIds.Contains(l.StudentId));
        }
        else if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            if (!activeYearId.HasValue) return [];
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, activeYearId.Value, ct);
            var secList = scope.SectionIds.ToList();
            q = q.Where(l => l.Student.Enrollments.Any(e =>
                e.AcademicYearId == activeYearId.Value && e.Status == EnrollmentStatus.Active && secList.Contains(e.SectionId)));
        }

        var items = await q.OrderByDescending(l => l.CreatedAtUtc).ToListAsync(ct);
        return items.Select(l =>
        {
            var en = l.Student.Enrollments.FirstOrDefault(e => activeYearId == null || e.AcademicYearId == activeYearId);
            return new LeaveRequestDto(
                l.Id, l.StudentId, l.Student.FullName,
                en?.ClassRoom.Name ?? "—", en?.Section.Name ?? "—",
                l.FromDate, l.ToDate, l.Reason, l.Status,
                l.RequestedByUser.FullName, l.ReviewedByUser?.FullName,
                l.ReviewedAtUtc, l.ReviewNote, l.CreatedAtUtc);
        }).ToList();
    }

    public async Task<LeaveRequestDto> CreateAsync(CreateLeaveRequest request, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        Guid studentId;

        if (currentUser.IsInRole(RoleCodes.Student))
        {
            studentId = await db.Students.Where(s => s.UserId == uid).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct)
                ?? throw new DomainException("STUDENT_NOT_FOUND", "Student profile not found.", 404);
        }
        else if (currentUser.IsInRole(RoleCodes.Parent))
        {
            if (!request.StudentId.HasValue)
                throw new DomainException("STUDENT_REQUIRED", "Select which child this leave request is for.", 400);
            var linked = await db.ParentStudents.AnyAsync(ps => ps.Parent.UserId == uid && ps.StudentId == request.StudentId.Value, ct);
            if (!linked) throw new DomainException("FORBIDDEN_CHILD", "You can only request leave for your own linked child.", 403);
            studentId = request.StudentId.Value;
        }
        else
        {
            if (!request.StudentId.HasValue)
                throw new DomainException("STUDENT_REQUIRED", "Select a student.", 400);
            studentId = request.StudentId.Value;
        }

        var leave = new LeaveRequest
        {
            StudentId = studentId,
            RequestedByUserId = uid,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            Reason = request.Reason.Trim(),
            Status = LeaveRequestStatus.Pending
        };
        db.LeaveRequests.Add(leave);
        await db.SaveChangesAsync(ct);

        return (await ListAsync(null, ct)).First(l => l.Id == leave.Id);
    }

    public async Task<LeaveRequestDto> ReviewAsync(Guid id, ReviewLeaveRequest request, CancellationToken ct = default)
    {
        var uid = currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);
        var leave = await db.LeaveRequests.Include(l => l.Student).FirstOrDefaultAsync(l => l.Id == id, ct)
            ?? throw new DomainException("LEAVE_NOT_FOUND", "Leave request not found.", 404);

        if (leave.Status != LeaveRequestStatus.Pending)
            throw new DomainException("LEAVE_ALREADY_REVIEWED", leave.Status switch
            {
                LeaveRequestStatus.Approved => "This leave request has already been approved.",
                LeaveRequestStatus.Rejected => "This leave request has already been rejected.",
                _ => "This leave request has already been cancelled.",
            }, 409);

        if (TeacherScopeHelper.IsScopedTeacher(currentUser))
        {
            var activeYearId = await db.AcademicYears.Where(y => y.IsActive).Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);
            if (!activeYearId.HasValue)
                throw new DomainException("LEAVE_SCOPE_DENIED", "You can only review leave requests for students in your assigned sections.", 403);
            var scope = await TeacherScopeHelper.GetRequiredScopeAsync(db, currentUser, activeYearId.Value, ct);
            var secList = scope.SectionIds.ToList();
            var allowed = await db.StudentEnrollments.AnyAsync(
                e => e.StudentId == leave.StudentId && e.AcademicYearId == activeYearId.Value && e.Status == EnrollmentStatus.Active && secList.Contains(e.SectionId), ct);
            if (!allowed)
                throw new DomainException("LEAVE_SCOPE_DENIED", "You can only review leave requests for students in your assigned sections.", 403);
        }

        var now = clock.UtcNow;
        leave.Status = request.Approve ? LeaveRequestStatus.Approved : LeaveRequestStatus.Rejected;
        leave.ReviewedByUserId = uid;
        leave.ReviewedAtUtc = now;
        leave.ReviewNote = request.ReviewNote?.Trim();

        // Automatically mark AttendanceRecord as Leave for each date when approved!
        if (request.Approve)
        {
            var activeYear = await db.AcademicYears.FirstOrDefaultAsync(y => y.IsActive, ct);
            var enrollment = activeYear is null ? null : await db.StudentEnrollments
                .FirstOrDefaultAsync(e => e.StudentId == leave.StudentId && e.AcademicYearId == activeYear.Id && e.Status == EnrollmentStatus.Active, ct);

            if (activeYear is not null && enrollment is not null)
            {
                var fallbackTeacherId = await db.Sections.Where(s => s.Id == enrollment.SectionId).Select(s => s.ClassTeacherId).FirstOrDefaultAsync(ct)
                    ?? await db.Teachers.Select(t => t.Id).FirstAsync(ct);

                for (var d = leave.FromDate; d <= leave.ToDate; d = d.AddDays(1))
                {
                    var session = await db.AttendanceSessions.FirstOrDefaultAsync(s =>
                        s.AcademicYearId == activeYear.Id &&
                        s.SectionId == enrollment.SectionId &&
                        s.AttendanceDate == d &&
                        s.Mode == AttendanceMode.Daily, ct);

                    if (session is null)
                    {
                        session = new AttendanceSession
                        {
                            AcademicYearId = activeYear.Id,
                            SectionId = enrollment.SectionId,
                            MarkedByTeacherId = fallbackTeacherId,
                            Mode = AttendanceMode.Daily,
                            AttendanceDate = d
                        };
                        db.AttendanceSessions.Add(session);
                    }

                    var rec = await db.AttendanceRecords.FirstOrDefaultAsync(r => r.SessionId == session.Id && r.StudentId == leave.StudentId, ct);
                    if (rec is null)
                    {
                        db.AttendanceRecords.Add(new AttendanceRecord
                        {
                            SessionId = session.Id,
                            StudentId = leave.StudentId,
                            Status = AttendanceStatus.Leave,
                            Remarks = "Approved leave",
                            MarkedViaLeaveId = leave.Id
                        });
                    }
                    else
                    {
                        rec.Status = AttendanceStatus.Leave;
                        rec.Remarks = "Approved leave";
                        rec.MarkedViaLeaveId = leave.Id;
                    }
                }
            }
        }

        await notificationSender.SendAsync(leave.Student.UserId, NotificationChannel.Push,
            $"Leave Request {leave.Status}",
            $"Your leave from {leave.FromDate:yyyy-MM-dd} to {leave.ToDate:yyyy-MM-dd} was {leave.Status}.",
            ct: ct);

        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = uid,
            Action = request.Approve ? "LEAVE_APPROVED" : "LEAVE_REJECTED",
            EntityType = nameof(LeaveRequest),
            EntityId = leave.Id.ToString(),
            NewValuesJson = JsonSerializer.Serialize(new { leave.StudentId, leave.FromDate, leave.ToDate, leave.Status }),
            IpAddress = currentUser.IpAddress,
            CorrelationId = currentUser.CorrelationId,
            OccurredAtUtc = now
        });

        await db.SaveChangesAsync(ct);
        return (await ListAsync(null, ct)).First(l => l.Id == leave.Id);
    }
}
