using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Modules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ClassDesk.Api.Authorization;

/// <summary>
/// The endpoint belongs to a feature the platform owner can switch off per institute
/// (see ClassDesk.Domain.Common.InstituteModules). Put it on a controller or on single actions.
/// With several features, the endpoint stays open while any one of them is on (e.g. exam types serve
/// both marks entry and online exams).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequiresModuleAttribute(params string[] modules) : Attribute
{
    public IReadOnlyList<string> Modules { get; } = modules;
}

/// <summary>
/// Refuses requests for a feature that is switched off for the institute, with a plain reason
/// ("The Fees and payments feature is turned off for this institute."). Runs after sign-in and role checks,
/// before the request body is checked, so people hear about the switched-off feature first.
/// Requests without an institute (platform console, payment webhooks, signed media links) are not affected.
/// </summary>
public sealed class InstituteModuleFilter(ICurrentTenant currentTenant, IInstituteModuleService modules) : IAsyncActionFilter
{
    /// <summary>Before ASP.NET Core's automatic 400 for invalid input (order -2000).</summary>
    public const int RunOrder = -3000;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // Method attributes come after class attributes, so the most specific one wins.
        var required = context.ActionDescriptor.EndpointMetadata.OfType<RequiresModuleAttribute>().LastOrDefault();
        if (required is { Modules.Count: > 0 } && currentTenant.TenantId is Guid tenantId &&
            !await AnyEnabledAsync(tenantId, required.Modules, context.HttpContext.RequestAborted))
        {
            var message = InstituteModuleService.DisabledMessage(required.Modules[0]);
            context.Result = new ObjectResult(ApiResponse<object>.Fail(
                message,
                [new ApiError("MODULE_DISABLED", message)],
                context.HttpContext.Items["CorrelationId"]?.ToString()))
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
            return;
        }

        await next();
    }

    private async Task<bool> AnyEnabledAsync(Guid tenantId, IReadOnlyList<string> required, CancellationToken ct)
    {
        foreach (var module in required)
            if (await modules.IsEnabledAsync(tenantId, module, ct)) return true;
        return false;
    }
}
