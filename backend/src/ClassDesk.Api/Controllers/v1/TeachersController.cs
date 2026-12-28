using ClassDesk.Api.Authorization;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Teachers;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/teachers")]
[Authorize(Policy = Policies.StaffOnly)]
public sealed class TeachersController(ITeacherService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<PagedResult<TeacherListItemDto>>>> List(
        [FromQuery] string? search,
        [FromQuery] bool? isActive,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        Ok(ApiResponse<PagedResult<TeacherListItemDto>>.Ok(
            await service.ListAsync(new TeacherQueryParams(search, isActive, page, pageSize), ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<TeacherListItemDto>>> GetById(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<TeacherListItemDto>.Ok(await service.GetByIdAsync(id, ct), correlationId: currentUser.CorrelationId));

    [HttpPost]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<TeacherListItemDto>>> Create(
        [FromBody] SaveTeacherRequest request, [FromServices] IValidator<SaveTeacherRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<TeacherListItemDto>.Ok(await service.CreateAsync(request, ct), "Teacher created. They must change their password on first login.", currentUser.CorrelationId));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<TeacherListItemDto>>> Update(
        Guid id, [FromBody] SaveTeacherRequest request, [FromServices] IValidator<SaveTeacherRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return Ok(ApiResponse<TeacherListItemDto>.Ok(await service.UpdateAsync(id, request, ct), "Teacher updated.", currentUser.CorrelationId));
    }

    [HttpPatch("{id:guid}/status")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<TeacherListItemDto>>> SetStatus(
        Guid id, [FromBody] StatusRequest request, CancellationToken ct) =>
        Ok(ApiResponse<TeacherListItemDto>.Ok(await service.SetStatusAsync(id, request.IsActive, ct),
            request.IsActive ? "Teacher activated." : "Teacher deactivated.", currentUser.CorrelationId));

    [HttpGet("export")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Export([FromQuery] string? search, [FromQuery] bool? isActive, CancellationToken ct)
    {
        var bytes = await service.ExportAsync(new TeacherQueryParams(search, isActive), ct);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "classdesk-teachers.xlsx");
    }

    public sealed record StatusRequest(bool IsActive);
}
