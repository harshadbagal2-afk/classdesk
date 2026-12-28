using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Platform;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ClassDesk.Application.Features.Modules;

/// <summary>One feature switch as the super admin sees it.</summary>
public sealed record InstituteModuleDto(string Code, string Name, bool IsEnabled, bool OnByDefault);

/// <summary>Switches to save: feature code → on (true) or off (false). Features left out keep their current state.</summary>
public sealed record UpdateInstituteModulesRequest(IReadOnlyDictionary<string, bool>? Modules);

/// <summary>Which features each institute has, and the platform owner's switches for them.</summary>
public interface IInstituteModuleService
{
    /// <summary>Features that are on for the institute, in display order.</summary>
    Task<IReadOnlyList<string>> GetEnabledAsync(Guid tenantId, CancellationToken ct = default);

    Task<bool> IsEnabledAsync(Guid tenantId, string module, CancellationToken ct = default);

    /// <summary>Features that are on for the institute being worked in; null on the platform console.</summary>
    Task<IReadOnlyList<string>?> GetForCurrentInstituteAsync(CancellationToken ct = default);

    /// <summary>Refuses with MODULE_DISABLED when the feature is off for the institute being worked in.</summary>
    Task EnsureEnabledAsync(string module, CancellationToken ct = default);

    /// <summary>Super admin: every switch for one institute.</summary>
    Task<IReadOnlyList<InstituteModuleDto>> GetSwitchesAsync(Guid tenantId, CancellationToken ct = default);

    /// <summary>Super admin: turn features on or off for one institute.</summary>
    Task<IReadOnlyList<InstituteModuleDto>> UpdateSwitchesAsync(Guid tenantId, UpdateInstituteModulesRequest request, CancellationToken ct = default);
}

public sealed class InstituteModuleService(
    IAppDbContext db,
    ICurrentUser currentUser,
    ICurrentTenant currentTenant,
    IMemoryCache cache,
    IDateTimeProvider clock) : IInstituteModuleService
{
    // Switches are read on every request to a switchable feature, so they're kept in memory briefly.
    // Saving clears this institute's entry at once; the time limit covers other server copies.
    private static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(1);

    private static string CacheKey(Guid tenantId) => $"institute-modules:{tenantId:N}";

    /// <summary>What people are told when they reach a switched-off feature.</summary>
    public static string DisabledMessage(string module) =>
        $"The {InstituteModules.NameOf(module)} feature is turned off for this institute.";

    public async Task<IReadOnlyList<string>> GetEnabledAsync(Guid tenantId, CancellationToken ct = default)
    {
        if (cache.TryGetValue(CacheKey(tenantId), out IReadOnlyList<string>? kept) && kept is not null) return kept;

        var saved = await db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.ModuleSettings)
            .FirstOrDefaultAsync(ct);
        var enabled = InstituteModules.Enabled(saved);
        cache.Set(CacheKey(tenantId), enabled, KeepFor);
        return enabled;
    }

    public async Task<bool> IsEnabledAsync(Guid tenantId, string module, CancellationToken ct = default) =>
        !InstituteModules.IsKnown(module) || (await GetEnabledAsync(tenantId, ct)).Contains(module);

    public async Task<IReadOnlyList<string>?> GetForCurrentInstituteAsync(CancellationToken ct = default) =>
        currentTenant.TenantId is Guid tenantId ? await GetEnabledAsync(tenantId, ct) : null;

    public async Task EnsureEnabledAsync(string module, CancellationToken ct = default)
    {
        if (currentTenant.TenantId is Guid tenantId && !await IsEnabledAsync(tenantId, module, ct))
            throw new DomainException("MODULE_DISABLED", DisabledMessage(module), 403);
    }

    public async Task<IReadOnlyList<InstituteModuleDto>> GetSwitchesAsync(Guid tenantId, CancellationToken ct = default)
    {
        EnsureSuperAdmin();
        var tenant = await FindTenantAsync(tenantId, ct);
        return ToSwitches(InstituteModules.Parse(tenant.ModuleSettings));
    }

    public async Task<IReadOnlyList<InstituteModuleDto>> UpdateSwitchesAsync(Guid tenantId, UpdateInstituteModulesRequest request, CancellationToken ct = default)
    {
        EnsureSuperAdmin();
        if (request.Modules is null || request.Modules.Count == 0)
            throw new DomainException("MODULES_REQUIRED", "Choose at least one feature to turn on or off.", 400);

        var unknown = request.Modules.Keys.FirstOrDefault(code => !InstituteModules.IsKnown(code));
        if (unknown is not null)
            throw new DomainException("UNKNOWN_MODULE", $"'{unknown}' is not a feature that can be turned on or off.", 400);

        var tenant = await FindTenantAsync(tenantId, ct);
        var saved = InstituteModules.Parse(tenant.ModuleSettings);
        var before = InstituteModules.Enabled(tenant.ModuleSettings);

        foreach (var (code, on) in request.Modules) saved[code] = on;
        tenant.ModuleSettings = InstituteModules.Serialize(saved);
        var after = InstituteModules.Enabled(tenant.ModuleSettings);

        db.AuditLogs.Add(new AuditLog
        {
            TenantId = tenant.Id,
            ActorUserId = currentUser.UserId,
            Action = "TENANT_MODULES_UPDATED",
            EntityType = nameof(Tenant),
            EntityId = tenant.Id.ToString(),
            OldValuesJson = global::System.Text.Json.JsonSerializer.Serialize(new { enabled = before }),
            NewValuesJson = global::System.Text.Json.JsonSerializer.Serialize(new { enabled = after }),
            IpAddress = currentUser.IpAddress,
            CorrelationId = currentUser.CorrelationId,
            OccurredAtUtc = clock.UtcNow
        });

        await db.SaveChangesAsync(ct);
        cache.Remove(CacheKey(tenant.Id));
        return ToSwitches(saved);
    }

    private static IReadOnlyList<InstituteModuleDto> ToSwitches(IReadOnlyDictionary<string, bool> saved) =>
        InstituteModules.All
            .Select(m => new InstituteModuleDto(m.Code, m.Name, InstituteModules.IsEnabled(saved, m.Code), m.OnByDefault))
            .ToArray();

    private async Task<Tenant> FindTenantAsync(Guid tenantId, CancellationToken ct) =>
        await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId && !t.IsDeleted, ct)
            ?? throw new DomainException("TENANT_NOT_FOUND", "School or institute not found.", 404);

    private void EnsureSuperAdmin()
    {
        if (!currentUser.IsInRole(RoleCodes.SuperAdmin))
            throw new DomainException("FORBIDDEN", "Only the platform Super Admin can access this resource.", 403);
    }
}
