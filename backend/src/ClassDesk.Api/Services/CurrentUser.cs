using System.Security.Claims;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Enums;

namespace ClassDesk.Api.Services;

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid? UserId
    {
        get
        {
            var raw = Principal?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Principal?.FindFirstValue("sub");
            return Guid.TryParse(raw, out var id) ? id : null;
        }
    }

    public string? Email => Principal?.FindFirstValue(ClaimTypes.Email) ?? Principal?.FindFirstValue("email");

    public IReadOnlyCollection<string> Roles =>
        Principal?.FindAll(ClaimTypes.Role).Select(c => c.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() ?? [];

    public bool MustChangePassword =>
        string.Equals(Principal?.FindFirstValue("must_change_password"), "true", StringComparison.OrdinalIgnoreCase);

    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? CorrelationId => accessor.HttpContext?.Items["CorrelationId"]?.ToString();

    public bool IsInRole(string roleCode) =>
        Roles.Contains(roleCode, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Fail-closed multi-tenant context.
/// Normal authenticated users are strictly scoped to their JWT "tenant_id" claim; X-Tenant-Id is ignored.
/// Only SUPER_ADMIN users may bypass (no header) or impersonate a specific institute (X-Tenant-Id header).
/// Background jobs / seeders can call BeginScope(...) explicitly.
/// </summary>
public sealed class CurrentTenant(IHttpContextAccessor accessor, ICurrentUser currentUser) : ICurrentTenant
{
    private readonly Stack<(Guid? TenantId, bool Bypass)> _scopes = new();

    public Guid? TenantId
    {
        get
        {
            if (_scopes.Count > 0) return _scopes.Peek().TenantId;

            var http = accessor.HttpContext;
            if (http is null || !currentUser.IsAuthenticated) return null;

            if (currentUser.IsInRole(RoleCodes.SuperAdmin))
            {
                if (http.Request.Headers.TryGetValue("X-Tenant-Id", out var headerVal) &&
                    Guid.TryParse(headerVal.FirstOrDefault(), out var targetTenantId))
                {
                    return targetTenantId;
                }
                return null;
            }

            var claim = http.User.FindFirstValue("tenant_id");
            return Guid.TryParse(claim, out var tenantId) ? tenantId : null;
        }
    }

    public bool IsBypassed
    {
        get
        {
            if (_scopes.Count > 0) return _scopes.Peek().Bypass;

            var http = accessor.HttpContext;
            if (http is null || !currentUser.IsAuthenticated) return false;

            if (currentUser.IsInRole(RoleCodes.SuperAdmin))
            {
                if (http.Request.Headers.TryGetValue("X-Tenant-Id", out var headerVal) &&
                    Guid.TryParse(headerVal.FirstOrDefault(), out _))
                {
                    return false;
                }
                return true;
            }

            return false;
        }
    }

    public IDisposable BeginScope(Guid? tenantId, bool bypass = false)
    {
        _scopes.Push((tenantId, bypass));
        return new ScopeHandle(_scopes);
    }

    private sealed class ScopeHandle(Stack<(Guid? TenantId, bool Bypass)> scopes) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (scopes.Count > 0) scopes.Pop();
        }
    }
}
