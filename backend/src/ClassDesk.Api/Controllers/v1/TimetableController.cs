using ClassDesk.Api.Authorization;
using ClassDesk.Domain.Common;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Timetable;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/timetable")]
[Authorize]
[RequiresModule(InstituteModules.Timetable)]
public sealed class TimetableController(ITimetableService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("section/{sectionId:guid}")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TimetableSlotDto>>>> GetSection(
        Guid sectionId, [FromQuery] Guid? academicYearId, [FromQuery] DateOnly? date, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<TimetableSlotDto>>.Ok(
            await service.GetSectionTimetableAsync(sectionId, academicYearId, date, ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("teacher/{teacherId:guid}")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TimetableSlotDto>>>> GetTeacher(
        Guid teacherId, [FromQuery] Guid? academicYearId, [FromQuery] DateOnly? date, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<TimetableSlotDto>>.Ok(
            await service.GetTeacherTimetableAsync(teacherId, academicYearId, date, ct),
            correlationId: currentUser.CorrelationId));

    /// <param name="date">Optional: fills in substitutes and cancelled periods for the 7 days starting on this date.</param>
    [HttpGet("my")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TimetableSlotDto>>>> GetMy(
        [FromQuery] Guid? academicYearId, [FromQuery] DateOnly? date, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<TimetableSlotDto>>.Ok(
            await service.GetMyTimetableAsync(academicYearId, date, ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("today")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TimetableSlotDto>>>> GetToday(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<TimetableSlotDto>>.Ok(
            await service.GetTodayClassesAsync(ct),
            correlationId: currentUser.CorrelationId));

    [HttpPost("slots")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<TimetableSlotDto>>> CreateSlot(
        [FromBody] SaveTimetableSlotRequest request, [FromServices] IValidator<SaveTimetableSlotRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<TimetableSlotDto>.Ok(await service.CreateSlotAsync(request, ct), "Timetable slot added and students notified.", currentUser.CorrelationId));
    }

    [HttpPut("slots/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<TimetableSlotDto>>> UpdateSlot(
        Guid id, [FromBody] SaveTimetableSlotRequest request, [FromServices] IValidator<SaveTimetableSlotRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return Ok(ApiResponse<TimetableSlotDto>.Ok(await service.UpdateSlotAsync(id, request, ct), "Timetable slot updated.", currentUser.CorrelationId));
    }

    [HttpDelete("slots/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<object>>> DeleteSlot(Guid id, CancellationToken ct)
    {
        await service.DeleteSlotAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Timetable slot removed.", currentUser.CorrelationId));
    }

    [HttpGet("substitutions")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TimetableSubstitutionDto>>>> GetSubstitutions(
        [FromQuery] DateOnly? date, [FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<TimetableSubstitutionDto>>.Ok(
            await service.GetSubstitutionsAsync(date, academicYearId, ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("free-teachers")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<FreeTeacherDto>>>> GetFreeTeachers(
        [FromQuery] Guid academicYearId,
        [FromQuery] DateOnly date,
        [FromQuery] TimeOnly startTime,
        [FromQuery] TimeOnly endTime,
        CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<FreeTeacherDto>>.Ok(
            await service.GetFreeTeachersAsync(academicYearId, date, startTime, endTime, ct),
            correlationId: currentUser.CorrelationId));

    [HttpPost("substitutions")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<TimetableSubstitutionDto>>> CreateSubstitution(
        [FromBody] CreateSubstitutionRequest request, [FromServices] IValidator<CreateSubstitutionRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<TimetableSubstitutionDto>.Ok(await service.CreateSubstitutionAsync(request, ct), "Substitute teacher assigned.", currentUser.CorrelationId));
    }

    [HttpDelete("substitutions/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<object>>> DeleteSubstitution(Guid id, CancellationToken ct)
    {
        await service.DeleteSubstitutionAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Substitution cancelled.", currentUser.CorrelationId));
    }

    /// <summary>Substitute teachers and cancelled periods together. Pass a date, or a range (from / to).</summary>
    [HttpGet("changes")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TimetableSubstitutionDto>>>> GetChanges(
        [FromQuery] DateOnly? date, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<TimetableSubstitutionDto>>.Ok(
            await service.GetChangesAsync(date, from, to, academicYearId, ct),
            correlationId: currentUser.CorrelationId));

    /// <summary>Cancels one period on one date (admins only).</summary>
    [HttpPost("cancellations")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<TimetableSubstitutionDto>>> CancelPeriod(
        [FromBody] CancelPeriodRequest request, [FromServices] IValidator<CancelPeriodRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var result = await service.CancelPeriodAsync(request, ct);
        var message = request.NotifyStudentsAndParents ? "Period cancelled. Students and parents have been told." : "Period cancelled.";
        return StatusCode(StatusCodes.Status201Created, ApiResponse<TimetableSubstitutionDto>.Ok(result, message, currentUser.CorrelationId));
    }

    /// <summary>Puts a cancelled period back on (admins only).</summary>
    [HttpDelete("cancellations/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<object>>> RestorePeriod(Guid id, [FromQuery] bool notify = true, CancellationToken ct = default)
    {
        await service.RestorePeriodAsync(id, notify, ct);
        return Ok(ApiResponse<object>.Ok(new { restored = true }, "Period restored.", currentUser.CorrelationId));
    }
}
