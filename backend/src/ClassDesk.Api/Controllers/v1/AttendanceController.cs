using ClassDesk.Api.Authorization;
using ClassDesk.Domain.Common;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Attendance;
using ClassDesk.Domain.Enums;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/attendance")]
[Authorize]
[RequiresModule(InstituteModules.Attendance)]
public sealed class AttendanceController(IAttendanceService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("session")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<AttendanceSessionDetailDto>>> GetSession(
        [FromQuery] Guid sectionId,
        [FromQuery] DateOnly date,
        [FromQuery] AttendanceMode mode = AttendanceMode.Daily,
        [FromQuery] Guid? subjectId = null,
        [FromQuery] Guid? timetableSlotId = null,
        [FromQuery] Guid? academicYearId = null,
        CancellationToken ct = default) =>
        Ok(ApiResponse<AttendanceSessionDetailDto>.Ok(
            await service.GetSessionAsync(sectionId, date, mode, subjectId, timetableSlotId, academicYearId, ct),
            correlationId: currentUser.CorrelationId));

    [HttpPost("sessions")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<AttendanceSessionDetailDto>>> SaveSession(
        [FromBody] SaveAttendanceSessionRequest request, [FromServices] IValidator<SaveAttendanceSessionRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return Ok(ApiResponse<AttendanceSessionDetailDto>.Ok(
            await service.SaveSessionAsync(request, ct),
            "Attendance saved.",
            currentUser.CorrelationId));
    }

    [HttpPost("sessions/{sessionId:guid}/qr")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<QrCodeResponse>>> GenerateQr(Guid sessionId, CancellationToken ct) =>
        Ok(ApiResponse<QrCodeResponse>.Ok(
            await service.GenerateQrAsync(sessionId, ct),
            "QR code generated (valid for 60 seconds).",
            currentUser.CorrelationId));

    [HttpPost("qr/check-in")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    public async Task<ActionResult<ApiResponse<QrCheckInResult>>> CheckInByQr(
        [FromBody] QrCheckInRequest request, [FromServices] IValidator<QrCheckInRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return Ok(ApiResponse<QrCheckInResult>.Ok(
            await service.CheckInByQrAsync(request, ct),
            "Attendance marked Present via QR.",
            currentUser.CorrelationId));
    }

    [HttpGet("my-summary")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    public async Task<ActionResult<ApiResponse<StudentAttendanceSummaryDto>>> GetMySummary(
        [FromQuery] Guid? academicYearId, [FromQuery] int? month, [FromQuery] int? year, CancellationToken ct) =>
        Ok(ApiResponse<StudentAttendanceSummaryDto>.Ok(
            await service.GetMySummaryAsync(academicYearId, month, year, ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("student/{studentId:guid}")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<ApiResponse<StudentAttendanceSummaryDto>>> GetStudentSummary(
        Guid studentId, [FromQuery] Guid? academicYearId, [FromQuery] int? month, [FromQuery] int? year, CancellationToken ct) =>
        Ok(ApiResponse<StudentAttendanceSummaryDto>.Ok(
            await service.GetStudentSummaryAsync(studentId, academicYearId, month, year, ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("low-attendance")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<LowAttendanceStudentDto>>>> GetLowAttendance(
        [FromQuery] Guid? academicYearId, [FromQuery] decimal? thresholdPercent, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<LowAttendanceStudentDto>>.Ok(
            await service.GetLowAttendanceAsync(academicYearId, thresholdPercent, ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("section-trend")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SectionDailyTrendDto>>>> GetSectionTrend(
        [FromQuery] Guid sectionId, [FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<SectionDailyTrendDto>>.Ok(
            await service.GetSectionTrendAsync(sectionId, from, to, academicYearId, ct),
            correlationId: currentUser.CorrelationId));
}
