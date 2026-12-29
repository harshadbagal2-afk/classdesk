using ClassDesk.Api.Authorization;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/system")]
public sealed class SystemController(
    IAppDbContext db,
    IConfiguration configuration,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    IFileStorageService fileStorage) : ControllerBase
{
    [HttpGet("health")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<object>>> Health(CancellationToken ct)
    {
        var canConnect = await ((DbContext)db).Database.CanConnectAsync(ct);
        return Ok(ApiResponse<object>.Ok(new
        {
            status = canConnect ? "healthy" : "degraded",
            utcNow = clock.UtcNow,
            service = "ClassDesk.Api",
            version = "v1"
        }, correlationId: currentUser.CorrelationId));
    }

    [HttpGet("info")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<ActionResult<ApiResponse<object>>> Info(CancellationToken ct)
    {
        var activeYear = await db.AcademicYears.AsNoTracking()
            .Where(y => y.IsActive)
            .Select(y => new { y.Id, y.Name, y.StartDate, y.EndDate })
            .FirstOrDefaultAsync(ct);

        var counts = new
        {
            users = await db.Users.CountAsync(ct),
            students = await db.Students.CountAsync(ct),
            teachers = await db.Teachers.CountAsync(ct),
            classes = await db.ClassRooms.CountAsync(ct),
            invoices = await db.Invoices.CountAsync(ct),
            payments = await db.Payments.CountAsync(ct)
        };

        var efProvider = ((DbContext)db).Database.ProviderName ?? "";
        var activeProvider = efProvider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase)
            ? "PostgreSql (Neon)"
            : efProvider.Contains("Sqlite", StringComparison.OrdinalIgnoreCase)
                ? "Sqlite"
                : (configuration["Database:Provider"] ?? "Unknown");

        var storageProvider = fileStorage.GetType().Name.Contains("S3", StringComparison.OrdinalIgnoreCase)
            ? "S3 (Neon Object Storage)"
            : "Local";

        return Ok(ApiResponse<object>.Ok(new
        {
            databaseProvider = activeProvider,
            storageProvider,
            activeAcademicYear = activeYear,
            counts
        }, correlationId: currentUser.CorrelationId));
    }

    [HttpGet("admin-check")]
    [Authorize(Policy = Policies.AdminOnly)]
    public ActionResult<ApiResponse<object>> AdminCheck() =>
        Ok(ApiResponse<object>.Ok(new { access = "ADMIN", roles = currentUser.Roles }, correlationId: currentUser.CorrelationId));

    [HttpGet("fees-check")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public ActionResult<ApiResponse<object>> FeesCheck() =>
        Ok(ApiResponse<object>.Ok(new { access = "FEES", roles = currentUser.Roles }, correlationId: currentUser.CorrelationId));

    [HttpGet("teacher-check")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public ActionResult<ApiResponse<object>> TeacherCheck() =>
        Ok(ApiResponse<object>.Ok(new { access = "TEACHER", roles = currentUser.Roles }, correlationId: currentUser.CorrelationId));

    [HttpGet("student-check")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    public ActionResult<ApiResponse<object>> StudentCheck() =>
        Ok(ApiResponse<object>.Ok(new { access = "STUDENT", roles = currentUser.Roles }, correlationId: currentUser.CorrelationId));

    [HttpGet("audit-logs")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<PagedResult<object>>>> AuditLogs(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        [FromQuery] string? action = null,
        [FromQuery] string? entityType = null,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.AuditLogs.AsNoTracking().Include(a => a.ActorUser).AsQueryable();
        if (!string.IsNullOrWhiteSpace(action))
            query = query.Where(a => a.Action.ToLower().Contains(action.Trim().ToLower()));
        if (!string.IsNullOrWhiteSpace(entityType))
            query = query.Where(a => a.EntityType.ToLower() == entityType.Trim().ToLower());
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(a =>
                a.Action.ToLower().Contains(term) ||
                a.EntityType.ToLower().Contains(term) ||
                (a.ActorUser != null && a.ActorUser.FullName.ToLower().Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.OccurredAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => (object)new
            {
                a.Id,
                a.ActorUserId,
                actorName = a.ActorUser != null ? a.ActorUser.FullName : "System",
                a.Action,
                a.EntityType,
                a.EntityId,
                a.OldValuesJson,
                a.NewValuesJson,
                a.IpAddress,
                a.CorrelationId,
                a.OccurredAtUtc
            })
            .ToListAsync(ct);

        return Ok(ApiResponse<PagedResult<object>>.Ok(new PagedResult<object>
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = total
        }, correlationId: currentUser.CorrelationId));
    }
}
