using ClassDesk.Domain.Enums;

namespace ClassDesk.Application.Features.Auth;

public sealed record LoginRequest(string Identifier, string Password, string? DeviceInfo = null);

public sealed record RefreshTokenRequest(string RefreshToken, string? DeviceInfo = null);

public sealed record LogoutRequest(string? RefreshToken = null);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record ForgotPasswordRequest(string Identifier);

public sealed record ResetPasswordRequest(string Token, string NewPassword);

public sealed record AdminCreateUserRequest(
    string FullName,
    string? Email,
    string? Phone,
    string TemporaryPassword,
    IReadOnlyList<string> RoleCodes);

public sealed record UserSummaryDto(
    Guid Id,
    string FullName,
    string? Email,
    string? Phone,
    IReadOnlyList<string> Roles,
    bool MustChangePassword,
    string PreferredLanguage,
    string RedirectPath,
    Guid? StudentId,
    Guid? TeacherId,
    Guid? ParentId,
    DateTime? LastLoginAtUtc,
    Guid? TenantId = null,
    string? TenantName = null,
    string? TenantCode = null,
    // School or Coaching — lets the apps use the right words (section vs batch). Null for super admins.
    InstituteType? InstituteType = null,
    // Features switched on for the institute (InstituteModules codes) — the apps hide the rest.
    // Null on the platform console.
    IReadOnlyList<string>? EnabledModules = null);

public sealed record AuthTokenResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    UserSummaryDto User);

public sealed record ForgotPasswordResponse(
    string Message,
    string? DevResetToken = null);

public static class AuthRedirectHelper
{
    public static string GetLandingPath(IReadOnlyCollection<string> roles)
    {
        if (roles.Contains(RoleCodes.SuperAdmin) && !roles.Contains(RoleCodes.Admin))
            return "/super-admin";
        if (roles.Contains(RoleCodes.SuperAdmin) || roles.Contains(RoleCodes.Admin))
            return "/dashboard";
        if (roles.Contains(RoleCodes.Accountant))
            return "/fees";
        if (roles.Contains(RoleCodes.Teacher))
            return "/teacher/home";
        if (roles.Contains(RoleCodes.Student))
            return "/student/home";
        if (roles.Contains(RoleCodes.Parent))
            return "/parent/home";
        return "/";
    }
}
