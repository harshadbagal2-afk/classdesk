using ClassDesk.Api.Authorization;
using ClassDesk.Domain.Common;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Attendance;
using ClassDesk.Application.Features.Fees;
using ClassDesk.Application.Features.Homework;
using ClassDesk.Application.Features.Marks;
using ClassDesk.Application.Features.Notifications;
using ClassDesk.Application.Features.Timetable;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/notifications")]
[Authorize]
public sealed class NotificationsController(INotificationCenterService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpPost("device-tokens")]
    public async Task<ActionResult<ApiResponse<object>>> RegisterToken([FromBody] RegisterDeviceTokenRequest request, CancellationToken ct)
    {
        await service.RegisterDeviceTokenAsync(request, ct);
        return Ok(ApiResponse<object>.Ok(new { registered = true }, "Device registered for push notifications.", currentUser.CorrelationId));
    }

    [HttpDelete("device-tokens")]
    public async Task<ActionResult<ApiResponse<object>>> UnregisterToken([FromBody] UnregisterDeviceTokenRequest request, CancellationToken ct)
    {
        await service.UnregisterDeviceTokenAsync(request, ct);
        return Ok(ApiResponse<object>.Ok(new { unregistered = true }, correlationId: currentUser.CorrelationId));
    }

    [HttpGet("my")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<NotificationLogItemDto>>>> GetMy([FromQuery] int limit = 25, CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<NotificationLogItemDto>>.Ok(await service.GetMyNotificationsAsync(limit, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("run-reminders")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<object>>> RunReminders(CancellationToken ct)
    {
        var sent = await service.RunScheduledRemindersAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { sentCount = sent }, $"Sent {sent} reminder(s).", currentUser.CorrelationId));
    }
}

[ApiController]
[Route("api/v1/parent")]
[Authorize(Policy = Policies.ParentOrAdmin)]
public sealed class ParentController(IParentPortalService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("children")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ParentChildDto>>>> GetChildren(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<ParentChildDto>>.Ok(await service.GetChildrenAsync(ct), correlationId: currentUser.CorrelationId));

    [HttpGet("children/{studentId:guid}/attendance")]
    [RequiresModule(InstituteModules.Attendance)]
    public async Task<ActionResult<ApiResponse<StudentAttendanceSummaryDto>>> GetChildAttendance(Guid studentId, [FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<StudentAttendanceSummaryDto>.Ok(await service.GetChildAttendanceAsync(studentId, academicYearId, ct), correlationId: currentUser.CorrelationId));

    [HttpGet("children/{studentId:guid}/marks")]
    [RequiresModule(InstituteModules.Marks)]
    public async Task<ActionResult<ApiResponse<StudentProgressDto>>> GetChildMarks(Guid studentId, [FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<StudentProgressDto>.Ok(await service.GetChildMarksAsync(studentId, academicYearId, ct), correlationId: currentUser.CorrelationId));

    [HttpGet("children/{studentId:guid}/fees")]
    [RequiresModule(InstituteModules.Fees)]
    public async Task<ActionResult<ApiResponse<StudentFeeLedgerDto>>> GetChildFees(Guid studentId, [FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<StudentFeeLedgerDto>.Ok(await service.GetChildFeesAsync(studentId, academicYearId, ct), correlationId: currentUser.CorrelationId));

    [HttpGet("children/{studentId:guid}/report-card")]
    [RequiresModule(InstituteModules.Marks)]
    public async Task<IActionResult> GetChildReportCard(
        Guid studentId, [FromQuery] Guid? academicYearId, [FromQuery] Guid examTypeId, CancellationToken ct)
    {
        var pdf = await service.GetChildReportCardPdfAsync(studentId, academicYearId, examTypeId, ct);
        return File(pdf, "application/pdf", $"report-card-{studentId:N}.pdf");
    }

    [HttpGet("children/{studentId:guid}/timetable")]
    [RequiresModule(InstituteModules.Timetable)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TimetableSlotDto>>>> GetChildTimetable(
        Guid studentId, [FromQuery] Guid? academicYearId, [FromQuery] DateOnly? date, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<TimetableSlotDto>>.Ok(
            await service.GetChildTimetableAsync(studentId, academicYearId, date, ct), correlationId: currentUser.CorrelationId));

    [HttpGet("children/{studentId:guid}/homework")]
    [RequiresModule(InstituteModules.Homework)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AssignmentDto>>>> GetChildHomework(
        Guid studentId, [FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<AssignmentDto>>.Ok(
            await service.GetChildHomeworkAsync(studentId, academicYearId, ct), correlationId: currentUser.CorrelationId));
}
