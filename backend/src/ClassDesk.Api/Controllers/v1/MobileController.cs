using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Mobile;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/mobile")]
[Authorize]
public sealed class MobileController(IMobileService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("home")]
    public async Task<ActionResult<ApiResponse<MobileHomeResponse>>> GetHome(
        [FromQuery] string? activeRole = null,
        [FromQuery] Guid? childStudentId = null,
        CancellationToken ct = default) =>
        Ok(ApiResponse<MobileHomeResponse>.Ok(
            await service.GetHomeAsync(activeRole, childStudentId, ct),
            correlationId: currentUser.CorrelationId));
}
