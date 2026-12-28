using ClassDesk.Api.Authorization;
using ClassDesk.Domain.Common;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Leaves;
using ClassDesk.Domain.Enums;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/leaves")]
[Authorize]
[RequiresModule(InstituteModules.Leaves)]
public sealed class LeavesController(ILeaveService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<LeaveRequestDto>>>> List([FromQuery] LeaveRequestStatus? status, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<LeaveRequestDto>>.Ok(await service.ListAsync(status, ct), correlationId: currentUser.CorrelationId));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<LeaveRequestDto>>> Create(
        [FromBody] CreateLeaveRequest request, [FromServices] IValidator<CreateLeaveRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<LeaveRequestDto>.Ok(await service.CreateAsync(request, ct), "Leave request submitted.", currentUser.CorrelationId));
    }

    [HttpPost("{id:guid}/review")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<LeaveRequestDto>>> Review(
        Guid id, [FromBody] ReviewLeaveRequest request, CancellationToken ct) =>
        Ok(ApiResponse<LeaveRequestDto>.Ok(
            await service.ReviewAsync(id, request, ct),
            request.Approve ? "Leave approved and attendance marked as Leave." : "Leave rejected.",
            currentUser.CorrelationId));
}
