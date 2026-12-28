using ClassDesk.Api.Authorization;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Modules;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(
    IAuthService authService,
    ICurrentUser currentUser,
    IHostEnvironment env) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<ApiResponse<AuthTokenResponse>>> Login(
        [FromBody] LoginRequest request,
        [FromServices] IValidator<LoginRequest> validator,
        CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var result = await authService.LoginAsync(request, ct);
        return Ok(ApiResponse<AuthTokenResponse>.Ok(result, "Signed in successfully.", currentUser.CorrelationId));
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<ApiResponse<AuthTokenResponse>>> Refresh(
        [FromBody] RefreshTokenRequest request,
        [FromServices] IValidator<RefreshTokenRequest> validator,
        CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var result = await authService.RefreshAsync(request, ct);
        return Ok(ApiResponse<AuthTokenResponse>.Ok(result, "Token refreshed.", currentUser.CorrelationId));
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<object>>> Logout([FromBody] LogoutRequest request, CancellationToken ct)
    {
        await authService.LogoutAsync(request, ct);
        return Ok(ApiResponse<object>.Ok(new { loggedOut = true }, "Signed out.", currentUser.CorrelationId));
    }

    [HttpPost("logout-all")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> LogoutAll(CancellationToken ct)
    {
        var revoked = await authService.LogoutAllAsync(ct);
        return Ok(ApiResponse<object>.Ok(new { revokedSessions = revoked }, "Signed out from all devices.", currentUser.CorrelationId));
    }

    [HttpPost("change-password")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        [FromServices] IValidator<ChangePasswordRequest> validator,
        CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        await authService.ChangePasswordAsync(request, ct);
        return Ok(ApiResponse<object>.Ok(new { changed = true }, "Password changed. Please sign in again with your new password.", currentUser.CorrelationId));
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<ApiResponse<ForgotPasswordResponse>>> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        [FromServices] IValidator<ForgotPasswordRequest> validator,
        CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var result = await authService.ForgotPasswordAsync(request, exposeDevToken: env.IsDevelopment(), ct);
        return Ok(ApiResponse<ForgotPasswordResponse>.Ok(result, result.Message, currentUser.CorrelationId));
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<ApiResponse<object>>> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        [FromServices] IValidator<ResetPasswordRequest> validator,
        CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        await authService.ResetPasswordAsync(request, ct);
        return Ok(ApiResponse<object>.Ok(new { reset = true }, "Password reset successfully. Please sign in.", currentUser.CorrelationId));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<UserSummaryDto>>> Me([FromServices] IInstituteModuleService modules, CancellationToken ct)
    {
        var profile = await authService.GetMeAsync(ct);
        // A super admin working inside an institute gets that institute's features (their own account has none).
        if (profile.EnabledModules is null)
            profile = profile with { EnabledModules = await modules.GetForCurrentInstituteAsync(ct) };
        return Ok(ApiResponse<UserSummaryDto>.Ok(profile, correlationId: currentUser.CorrelationId));
    }

    public sealed record UpdateLanguageRequest(string Language);

    /// <summary>Remembers the user's app language so the website and the mobile app open in it.</summary>
    [HttpPut("me/language")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> UpdateLanguage([FromBody] UpdateLanguageRequest request, CancellationToken ct)
    {
        var language = await authService.UpdateLanguageAsync(request.Language, ct);
        return Ok(ApiResponse<object>.Ok(new { language }, "Language saved.", currentUser.CorrelationId));
    }

    [HttpPost("users")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<UserSummaryDto>>> CreateUser(
        [FromBody] AdminCreateUserRequest request,
        [FromServices] IValidator<AdminCreateUserRequest> validator,
        CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var created = await authService.CreateUserByAdminAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<UserSummaryDto>.Ok(created, "User created. They must change their temporary password on first login.", currentUser.CorrelationId));
    }
}
