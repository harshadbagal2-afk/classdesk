using System.Text.Json;
using ClassDesk.Application.Common.Models;
using ClassDesk.Domain.Exceptions;
using FluentValidation;

namespace ClassDesk.Api.Middleware;

public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers[HeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(correlationId))
            correlationId = Guid.NewGuid().ToString("N");

        context.Items["CorrelationId"] = correlationId;
        context.Response.Headers[HeaderName] = correlationId;
        await next(context);
    }
}

public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        var path = context.Request.Path.Value ?? string.Empty;
        if (path.StartsWith("/api/v1/media/", StringComparison.OrdinalIgnoreCase))
        {
            // Signed inline Study Material PDF/text previews open inside an <iframe> on the web portal (Vercel / localhost).
            context.Response.Headers["Content-Security-Policy"] =
                "frame-ancestors 'self' https://*.vercel.app http://localhost:* http://127.0.0.1:*";
        }
        else
        {
            context.Response.Headers["X-Frame-Options"] = "DENY";
        }
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        // Video meetings and online classes need the camera, microphone and screen sharing.
        context.Response.Headers["Permissions-Policy"] = "camera=(self), microphone=(self), display-capture=(self)";
        await next(context);
    }
}

public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger,
    IHostEnvironment env)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (DomainException ex)
        {
            await WriteErrorAsync(context, ex.StatusCode, ex.Message, [new ApiError(ex.Code, ex.Message)]);
        }
        catch (ValidationException ex)
        {
            var errors = ex.Errors
                .Select(e => new ApiError("VALIDATION_ERROR", e.ErrorMessage, e.PropertyName))
                .ToList();
            // The message itself carries the reasons, so even apps that only show it tell people what to fix.
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, InvalidRequestResponses.Summary(errors), errors);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
            var msg = env.IsDevelopment()
                ? $"Unexpected error: {ex.Message}"
                : "Something went wrong on the server. Please try again.";
            await WriteErrorAsync(context, StatusCodes.Status500InternalServerError, msg, [new ApiError("INTERNAL_ERROR", msg)]);
        }
    }

    private static async Task WriteErrorAsync(HttpContext context, int statusCode, string message, IReadOnlyList<ApiError> errors)
    {
        if (context.Response.HasStarted) return;
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        var correlationId = context.Items["CorrelationId"]?.ToString();
        var body = ApiResponse<object>.Fail(message, errors, correlationId);
        await context.Response.WriteAsync(JsonSerializer.Serialize(body, JsonOptions));
    }
}

public sealed class MustChangePasswordMiddleware(RequestDelegate next)
{
    private static readonly string[] AllowedPaths =
    [
        "/api/v1/auth/login",
        "/api/v1/auth/refresh",
        "/api/v1/auth/forgot-password",
        "/api/v1/auth/reset-password",
        "/api/v1/auth/change-password",
        "/api/v1/auth/logout",
        "/api/v1/auth/logout-all",
        "/api/v1/auth/me",
        "/api/v1/auth/me/language",
        "/api/v1/system/health"
    ];

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var mustChange = string.Equals(
                context.User.FindFirst("must_change_password")?.Value,
                "true",
                StringComparison.OrdinalIgnoreCase);

            var path = context.Request.Path.Value ?? string.Empty;
            if (mustChange &&
                path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) &&
                !AllowedPaths.Any(p => path.Equals(p, StringComparison.OrdinalIgnoreCase)))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                var correlationId = context.Items["CorrelationId"]?.ToString();
                var payload = ApiResponse<object>.Fail(
                    "You must change your temporary password before accessing other features.",
                    [new ApiError("AUTH_PASSWORD_CHANGE_REQUIRED", "Call POST /api/v1/auth/change-password first.")],
                    correlationId);
                await context.Response.WriteAsJsonAsync(payload);
                return;
            }
        }

        await next(context);
    }
}
