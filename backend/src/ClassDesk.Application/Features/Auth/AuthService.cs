using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace ClassDesk.Application.Features.Auth;

public interface IAuthService
{
    Task<AuthTokenResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<AuthTokenResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken ct = default);
    Task LogoutAsync(LogoutRequest request, CancellationToken ct = default);
    Task<int> LogoutAllAsync(CancellationToken ct = default);
    Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct = default);
    Task<ForgotPasswordResponse> ForgotPasswordAsync(ForgotPasswordRequest request, bool exposeDevToken, CancellationToken ct = default);
    Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default);
    Task<UserSummaryDto> GetMeAsync(CancellationToken ct = default);
    /// <summary>Saves the signed-in user's app language ("en", "hi" or "mr").</summary>
    Task<string> UpdateLanguageAsync(string language, CancellationToken ct = default);
    Task<UserSummaryDto> CreateUserByAdminAsync(AdminCreateUserRequest request, CancellationToken ct = default);
}

public sealed class AuthService(
    IAppDbContext db,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    ICurrentUser currentUser,
    ICurrentTenant currentTenant,
    IDateTimeProvider clock,
    INotificationSender notificationSender) : IAuthService
{
    public async Task<AuthTokenResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var user = await FindUserByIdentifierAsync(request.Identifier, includeProfiles: true, ct);
        if (user is null || !user.IsActive || user.IsDeleted || !passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            throw new DomainException("AUTH_INVALID_CREDENTIALS", "Invalid email/phone or password. Please check your credentials and try again.", 401);
        }

        if (user.TenantId.HasValue && (user.Tenant is null || user.Tenant.IsDeleted || !user.Tenant.IsActive))
        {
            throw new DomainException("TENANT_SUSPENDED", "Your school or institute account is currently suspended. Please contact ClassDesk support.", 403);
        }

        var now = clock.UtcNow;
        user.LastLoginAtUtc = now;
        if (passwordHasher.NeedsRehash(user.PasswordHash))
        {
            user.PasswordHash = passwordHasher.Hash(request.Password);
        }

        var roles = user.UserRoles.Select(ur => ur.Role.Code).Distinct().OrderBy(r => r).ToArray();
        var (response, _) = await IssueTokensAsync(user, roles, request.DeviceInfo, now, ct);

        using (currentTenant.BeginScope(user.TenantId, bypass: user.TenantId is null))
        {
            AddAuditLog(user.Id, "AUTH_LOGIN", nameof(User), user.Id.ToString(), null, new { request.DeviceInfo }, user.TenantId);
            await db.SaveChangesAsync(ct);
        }

        return response;
    }

    public async Task<AuthTokenResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken ct = default)
    {
        var tokenHash = tokenService.HashToken(request.RefreshToken);
        var existing = await db.RefreshTokens
            .IgnoreQueryFilters()
            .Include(rt => rt.User)
                .ThenInclude(u => u.Tenant)
            .Include(rt => rt.User)
                .ThenInclude(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
            .Include(rt => rt.User.StudentProfile)
            .Include(rt => rt.User.TeacherProfile)
            .Include(rt => rt.User.ParentProfile)
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, ct);

        var now = clock.UtcNow;

        if (existing is null)
            throw new DomainException("AUTH_INVALID_REFRESH_TOKEN", "Your session has expired. Please sign in again.", 401);

        // Reuse detection: revoked token presented again -> revoke all active sessions for that user.
        if (existing.RevokedAtUtc is not null)
        {
            await RevokeAllActiveTokensAsync(existing.UserId, "REFRESH_TOKEN_REUSE_DETECTED", now, ct);
            AddAuditLog(existing.UserId, "AUTH_REFRESH_REUSE_DETECTED", nameof(RefreshToken), existing.Id.ToString(), null, null, existing.User.TenantId);
            await db.SaveChangesAsync(ct);
            throw new DomainException("AUTH_TOKEN_REUSED", "Session invalidated for security. Please sign in again.", 401);
        }

        if (existing.ExpiresAtUtc <= now || !existing.User.IsActive || existing.User.IsDeleted)
            throw new DomainException("AUTH_SESSION_EXPIRED", "Your session has expired. Please sign in again.", 401);

        if (existing.User.TenantId.HasValue && (existing.User.Tenant is null || existing.User.Tenant.IsDeleted || !existing.User.Tenant.IsActive))
            throw new DomainException("TENANT_SUSPENDED", "Your school or institute account is currently suspended.", 403);

        var roles = existing.User.UserRoles.Select(ur => ur.Role.Code).Distinct().OrderBy(r => r).ToArray();
        var (response, newTokenEntity) = await IssueTokensAsync(existing.User, roles, request.DeviceInfo ?? existing.DeviceInfo, now, ct);

        existing.RevokedAtUtc = now;
        existing.RevokedReason = "ROTATED";
        existing.ReplacedByTokenId = newTokenEntity.Id;

        await db.SaveChangesAsync(ct);
        return response;
    }

    public async Task LogoutAsync(LogoutRequest request, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            var tokenHash = tokenService.HashToken(request.RefreshToken);
            var token = await db.RefreshTokens.FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, ct);
            if (token is not null && token.RevokedAtUtc is null)
            {
                token.RevokedAtUtc = now;
                token.RevokedReason = "LOGOUT";
                AddAuditLog(token.UserId, "AUTH_LOGOUT", nameof(RefreshToken), token.Id.ToString(), null, null);
                await db.SaveChangesAsync(ct);
            }
        }
    }

    public async Task<int> LogoutAllAsync(CancellationToken ct = default)
    {
        var userId = RequireUserId();
        var now = clock.UtcNow;
        var count = await RevokeAllActiveTokensAsync(userId, "LOGOUT_ALL_DEVICES", now, ct);
        AddAuditLog(userId, "AUTH_LOGOUT_ALL", nameof(User), userId.ToString(), null, new { revokedSessions = count });
        await db.SaveChangesAsync(ct);
        return count;
    }

    public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct = default)
    {
        var userId = RequireUserId();
        var user = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, ct)
            ?? throw new DomainException("USER_NOT_FOUND", "Account not found.", 404);

        if (!passwordHasher.Verify(request.CurrentPassword, user.PasswordHash))
            throw new DomainException("AUTH_WRONG_CURRENT_PASSWORD", "Current password is incorrect.", 400);

        var now = clock.UtcNow;
        user.PasswordHash = passwordHasher.Hash(request.NewPassword);
        user.MustChangePassword = false;

        await RevokeAllActiveTokensAsync(user.Id, "PASSWORD_CHANGED", now, ct);
        AddAuditLog(user.Id, "AUTH_PASSWORD_CHANGED", nameof(User), user.Id.ToString(), null, null);
        await db.SaveChangesAsync(ct);
    }

    public async Task<ForgotPasswordResponse> ForgotPasswordAsync(ForgotPasswordRequest request, bool exposeDevToken, CancellationToken ct = default)
    {
        const string neutralMessage = "If an active account matches that email or phone, password reset instructions have been sent.";
        var user = await FindUserByIdentifierAsync(request.Identifier, includeProfiles: false, ct);
        if (user is null || !user.IsActive || user.IsDeleted)
            return new ForgotPasswordResponse(neutralMessage);

        var rawToken = tokenService.GenerateSecureToken();
        var resetEntity = new PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = tokenService.HashToken(rawToken),
            ExpiresAtUtc = clock.UtcNow.AddMinutes(30)
        };
        db.PasswordResetTokens.Add(resetEntity);

        var channel = !string.IsNullOrWhiteSpace(user.Email) ? NotificationChannel.Email : NotificationChannel.Sms;
        using (currentTenant.BeginScope(user.TenantId, bypass: user.TenantId is null))
        {
            if (user.TenantId.HasValue)
            {
                await notificationSender.SendAsync(
                    user.Id,
                    channel,
                    "ClassDesk Password Reset",
                    $"Use this token within 30 minutes to reset your password: {rawToken}",
                    dedupKey: $"pwd-reset:{resetEntity.Id}",
                    ct: ct);
            }

            AddAuditLog(user.Id, "AUTH_PASSWORD_RESET_REQUESTED", nameof(User), user.Id.ToString(), null, null, user.TenantId);
            await db.SaveChangesAsync(ct);
        }

        return new ForgotPasswordResponse(neutralMessage, exposeDevToken ? rawToken : null);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default)
    {
        var tokenHash = tokenService.HashToken(request.Token);
        var now = clock.UtcNow;
        var resetToken = await db.PasswordResetTokens
            .IgnoreQueryFilters()
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

        if (resetToken is null || !resetToken.IsUsable(now) || !resetToken.User.IsActive || resetToken.User.IsDeleted)
            throw new DomainException("AUTH_INVALID_RESET_TOKEN", "This reset token is invalid or expired. Please request a new one.", 400);

        resetToken.UsedAtUtc = now;
        resetToken.User.PasswordHash = passwordHasher.Hash(request.NewPassword);
        resetToken.User.MustChangePassword = false;

        await RevokeAllActiveTokensAsync(resetToken.UserId, "PASSWORD_RESET", now, ct);
        AddAuditLog(resetToken.UserId, "AUTH_PASSWORD_RESET_COMPLETED", nameof(User), resetToken.UserId.ToString(), null, null);
        await db.SaveChangesAsync(ct);
    }

    public async Task<UserSummaryDto> GetMeAsync(CancellationToken ct = default)
    {
        var userId = RequireUserId();
        var user = await db.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(u => u.Tenant)
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .Include(u => u.StudentProfile)
            .Include(u => u.TeacherProfile)
            .Include(u => u.ParentProfile)
            .FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, ct)
            ?? throw new DomainException("USER_NOT_FOUND", "Account not found.", 404);

        var roles = user.UserRoles.Select(ur => ur.Role.Code).Distinct().OrderBy(r => r).ToArray();
        return MapUserSummary(user, roles);
    }

    public static readonly string[] SupportedLanguages = ["en", "hi", "mr"];

    public async Task<string> UpdateLanguageAsync(string language, CancellationToken ct = default)
    {
        var code = (language ?? string.Empty).Trim().ToLowerInvariant();
        if (!SupportedLanguages.Contains(code))
            throw new DomainException("LANGUAGE_NOT_SUPPORTED", "Choose English, Hindi or Marathi.", 400);

        var userId = RequireUserId();
        var user = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, ct)
            ?? throw new DomainException("USER_NOT_FOUND", "Account not found.", 404);
        if (user.PreferredLanguage != code)
        {
            user.PreferredLanguage = code;
            await db.SaveChangesAsync(ct);
        }
        return code;
    }

    public async Task<UserSummaryDto> CreateUserByAdminAsync(AdminCreateUserRequest request, CancellationToken ct = default)
    {
        var normalizedEmail = NormalizeEmail(request.Email);
        var normalizedPhone = NormalizePhone(request.Phone);

        if (normalizedEmail is not null && await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == normalizedEmail && !u.IsDeleted, ct))
            throw new DomainException("USER_EMAIL_EXISTS", "A user with this email already exists.", 409);

        if (normalizedPhone is not null && await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Phone == normalizedPhone && !u.IsDeleted, ct))
            throw new DomainException("USER_PHONE_EXISTS", "A user with this phone number already exists.", 409);

        var roleCodes = request.RoleCodes.Select(r => r.ToUpperInvariant()).Distinct().ToArray();
        if (roleCodes.Contains(RoleCodes.SuperAdmin) && !currentUser.IsInRole(RoleCodes.SuperAdmin))
            throw new DomainException("FORBIDDEN_ROLE", "Only the platform Super Admin can assign the SUPER_ADMIN role.", 403);

        var roles = await db.Roles.Where(r => roleCodes.Contains(r.Code)).ToListAsync(ct);
        if (roles.Count != roleCodes.Length)
            throw new DomainException("ROLE_NOT_FOUND", "One or more requested roles do not exist.", 400);

        var user = new User
        {
            TenantId = roleCodes.Contains(RoleCodes.SuperAdmin) ? null : currentTenant.TenantId,
            FullName = request.FullName.Trim(),
            Email = normalizedEmail,
            Phone = normalizedPhone,
            PasswordHash = passwordHasher.Hash(request.TemporaryPassword),
            MustChangePassword = true,
            IsActive = true
        };

        foreach (var role in roles)
        {
            user.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id, AssignedAtUtc = clock.UtcNow });
        }

        db.Users.Add(user);
        AddAuditLog(currentUser.UserId, "USER_CREATED", nameof(User), user.Id.ToString(), null,
            new { user.FullName, user.Email, user.Phone, Roles = roleCodes, user.MustChangePassword });
        await db.SaveChangesAsync(ct);

        return MapUserSummary(user, roleCodes);
    }

    private async Task<User?> FindUserByIdentifierAsync(string identifier, bool includeProfiles, CancellationToken ct)
    {
        var trimmed = identifier.Trim();
        var query = db.Users
            .IgnoreQueryFilters()
            .Include(u => u.Tenant)
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .AsQueryable();

        if (includeProfiles)
        {
            query = query
                .Include(u => u.StudentProfile)
                .Include(u => u.TeacherProfile)
                .Include(u => u.ParentProfile);
        }

        if (trimmed.Contains('@'))
        {
            var email = NormalizeEmail(trimmed);
            return await query.FirstOrDefaultAsync(u => u.Email == email && !u.IsDeleted, ct);
        }

        var phone = NormalizePhone(trimmed);
        return await query.FirstOrDefaultAsync(u => u.Phone == phone && !u.IsDeleted, ct);
    }

    private Task<(AuthTokenResponse Response, RefreshToken Entity)> IssueTokensAsync(
        User user,
        IReadOnlyCollection<string> roles,
        string? deviceInfo,
        DateTime now,
        CancellationToken ct)
    {
        var access = tokenService.CreateAccessToken(user, roles);
        var rawRefresh = tokenService.GenerateSecureToken();
        var refreshExpires = now.AddDays(tokenService.RefreshTokenExpiryDays);

        var refreshEntity = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = tokenService.HashToken(rawRefresh),
            DeviceInfo = deviceInfo?.Trim(),
            IpAddress = currentUser.IpAddress,
            ExpiresAtUtc = refreshExpires
        };

        db.RefreshTokens.Add(refreshEntity);

        var response = new AuthTokenResponse(
            access.Token,
            access.ExpiresAtUtc,
            rawRefresh,
            refreshExpires,
            MapUserSummary(user, roles));

        return Task.FromResult((response, refreshEntity));
    }

    private async Task<int> RevokeAllActiveTokensAsync(Guid userId, string reason, DateTime now, CancellationToken ct)
    {
        var activeTokens = await db.RefreshTokens
            .Where(rt => rt.UserId == userId && rt.RevokedAtUtc == null)
            .ToListAsync(ct);

        foreach (var token in activeTokens)
        {
            token.RevokedAtUtc = now;
            token.RevokedReason = reason;
        }

        return activeTokens.Count;
    }

    private void AddAuditLog(Guid? actorUserId, string action, string entityType, string entityId, object? oldVal, object? newVal, Guid? tenantId = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            TenantId = tenantId ?? currentTenant.TenantId,
            ActorUserId = actorUserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OldValuesJson = oldVal is null ? null : global::System.Text.Json.JsonSerializer.Serialize(oldVal),
            NewValuesJson = newVal is null ? null : global::System.Text.Json.JsonSerializer.Serialize(newVal),
            IpAddress = currentUser.IpAddress,
            CorrelationId = currentUser.CorrelationId,
            OccurredAtUtc = clock.UtcNow
        });
    }

    private Guid RequireUserId() =>
        currentUser.UserId ?? throw new DomainException("AUTH_UNAUTHORIZED", "Authentication required.", 401);

    private static string? NormalizeEmail(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(c => char.IsDigit(c) || c == '+').ToArray());
        return string.IsNullOrEmpty(digits) ? null : digits;
    }

    private static UserSummaryDto MapUserSummary(User user, IReadOnlyCollection<string> roles) =>
        new(
            user.Id,
            user.FullName,
            user.Email,
            user.Phone,
            roles.ToArray(),
            user.MustChangePassword,
            user.PreferredLanguage,
            AuthRedirectHelper.GetLandingPath(roles),
            user.StudentProfile?.Id,
            user.TeacherProfile?.Id,
            user.ParentProfile?.Id,
            user.LastLoginAtUtc,
            user.TenantId,
            user.Tenant?.Name,
            user.Tenant?.Code,
            user.Tenant?.InstituteType,
            user.Tenant is null ? null : InstituteModules.Enabled(user.Tenant.ModuleSettings));
}
