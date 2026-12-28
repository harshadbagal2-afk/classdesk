using ClassDesk.Api.Authorization;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Modules;
using ClassDesk.Application.Features.SuperAdmin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/super-admin")]
[Authorize(Policy = Policies.SuperAdminOnly)]
public sealed class SuperAdminController(ISuperAdminService service, IInstituteModuleService modules, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<ApiResponse<PlatformOverviewDto>>> GetOverview(CancellationToken ct) =>
        Ok(ApiResponse<PlatformOverviewDto>.Ok(
            await service.GetOverviewAsync(ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("tenants")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TenantSummaryDto>>>> GetTenants(
        [FromQuery] string? search = null,
        [FromQuery] bool? isActive = null,
        CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<TenantSummaryDto>>.Ok(
            await service.GetTenantsAsync(search, isActive, ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("tenants/{id:guid}")]
    public async Task<ActionResult<ApiResponse<TenantDetailDto>>> GetTenantDetail(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<TenantDetailDto>.Ok(
            await service.GetTenantDetailAsync(id, ct),
            correlationId: currentUser.CorrelationId));

    [HttpPost("tenants")]
    public async Task<ActionResult<ApiResponse<TenantDetailDto>>> CreateTenant(
        [FromBody] CreateTenantRequest request,
        CancellationToken ct)
    {
        var result = await service.CreateTenantAsync(request, ct);
        return StatusCode(201, ApiResponse<TenantDetailDto>.Ok(result, "Institute created with its Admin account.", currentUser.CorrelationId));
    }

    [HttpPut("tenants/{id:guid}")]
    public async Task<ActionResult<ApiResponse<TenantSummaryDto>>> UpdateTenant(
        Guid id,
        [FromBody] UpdateTenantRequest request,
        CancellationToken ct) =>
        Ok(ApiResponse<TenantSummaryDto>.Ok(
            await service.UpdateTenantAsync(id, request, ct),
            "Institute updated.",
            currentUser.CorrelationId));

    [HttpPatch("tenants/{id:guid}/status")]
    public async Task<ActionResult<ApiResponse<TenantSummaryDto>>> SetTenantStatus(
        Guid id,
        [FromBody] UpdateTenantStatusRequest request,
        CancellationToken ct) =>
        Ok(ApiResponse<TenantSummaryDto>.Ok(
            await service.SetTenantStatusAsync(id, request, ct),
            request.IsActive ? "Institute activated." : "Institute suspended.",
            currentUser.CorrelationId));

    /// <summary>The features this institute has; each can be switched on or off.</summary>
    [HttpGet("tenants/{id:guid}/modules")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<InstituteModuleDto>>>> GetTenantModules(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<InstituteModuleDto>>.Ok(
            await modules.GetSwitchesAsync(id, ct),
            correlationId: currentUser.CorrelationId));

    /// <summary>Turns features on or off for this institute. Its website and app follow straight away.</summary>
    [HttpPut("tenants/{id:guid}/modules")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<InstituteModuleDto>>>> UpdateTenantModules(
        Guid id,
        [FromBody] UpdateInstituteModulesRequest request,
        CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<InstituteModuleDto>>.Ok(
            await modules.UpdateSwitchesAsync(id, request, ct),
            "Features updated.",
            currentUser.CorrelationId));

    [HttpGet("tenants/{id:guid}/users")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TenantUserDto>>>> GetTenantUsers(
        Guid id,
        [FromQuery] string? role = null,
        [FromQuery] string? search = null,
        CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<TenantUserDto>>.Ok(
            await service.GetTenantUsersAsync(id, role, search, ct),
            correlationId: currentUser.CorrelationId));

    [HttpPost("tenants/{id:guid}/users")]
    public async Task<ActionResult<ApiResponse<TenantUserDto>>> CreateTenantUser(
        Guid id,
        [FromBody] CreateTenantUserRequest request,
        CancellationToken ct)
    {
        var result = await service.CreateTenantUserAsync(id, request, ct);
        return StatusCode(201, ApiResponse<TenantUserDto>.Ok(result, "User added to institute.", currentUser.CorrelationId));
    }

    [HttpPatch("users/{userId:guid}/status")]
    public async Task<ActionResult<ApiResponse<TenantUserDto>>> SetUserStatus(
        Guid userId,
        [FromBody] UpdateTenantUserStatusRequest request,
        CancellationToken ct) =>
        Ok(ApiResponse<TenantUserDto>.Ok(
            await service.SetUserStatusAsync(userId, request, ct),
            request.IsActive ? "User activated." : "User deactivated.",
            currentUser.CorrelationId));

    [HttpPost("users/{userId:guid}/reset-password")]
    public async Task<ActionResult<ApiResponse<object>>> ResetUserPassword(
        Guid userId,
        [FromBody] ResetTenantUserPasswordRequest request,
        CancellationToken ct)
    {
        await service.ResetUserPasswordAsync(userId, request, ct);
        return Ok(ApiResponse<object>.Ok(new { userId }, "Temporary password set. User will be forced to change it on next login.", currentUser.CorrelationId));
    }
}
