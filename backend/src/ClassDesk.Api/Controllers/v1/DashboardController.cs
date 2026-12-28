using ClassDesk.Api.Authorization;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/dashboard")]
[Authorize(Policy = Policies.AdminOrAccountant)]
public sealed class DashboardController(IDashboardService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<AdminDashboardDto>>> GetDashboard(
        [FromQuery] string preset = "AcademicYear",
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] Guid? academicYearId = null,
        CancellationToken ct = default) =>
        Ok(ApiResponse<AdminDashboardDto>.Ok(
            await service.GetDashboardAsync(preset, fromDate, toDate, academicYearId, ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("pending-approvals-count")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<PendingApprovalsCountDto>>> GetPendingApprovalsCount(CancellationToken ct) =>
        Ok(ApiResponse<PendingApprovalsCountDto>.Ok(
            await service.GetPendingApprovalsCountAsync(ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("search")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<ApiResponse<GlobalSearchResultDto>>> Search([FromQuery] string q, CancellationToken ct) =>
        Ok(ApiResponse<GlobalSearchResultDto>.Ok(await service.SearchAsync(q, ct), correlationId: currentUser.CorrelationId));
}

[ApiController]
[Route("api/v1/settings")]
[Authorize(Policy = Policies.AdminOnly)]
public sealed class SettingsController(IDashboardService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SettingItemDto>>>> GetAll(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<SettingItemDto>>.Ok(await service.GetSettingsAsync(ct), correlationId: currentUser.CorrelationId));

    [HttpPut]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SettingItemDto>>>> Update([FromBody] UpdateSettingsRequest request, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<SettingItemDto>>.Ok(await service.UpdateSettingsAsync(request, ct), "Settings saved.", currentUser.CorrelationId));

    [HttpGet("backup-export")]
    public async Task<IActionResult> BackupExport(CancellationToken ct)
    {
        var payload = await service.BuildBackupExportAsync(ct);
        var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(payload, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        return File(json, "application/json", $"classdesk-backup-snapshot-{DateTime.UtcNow:yyyyMMdd}.json");
    }
}
