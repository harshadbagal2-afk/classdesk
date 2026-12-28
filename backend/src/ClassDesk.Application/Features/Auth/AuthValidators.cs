using ClassDesk.Domain.Enums;
using FluentValidation;

namespace ClassDesk.Application.Features.Auth;

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Identifier).NotEmpty().WithMessage("Enter your email or phone number.").MaximumLength(200);
        RuleFor(x => x.Password).NotEmpty().WithMessage("Enter your password.").MaximumLength(200);
    }
}

public sealed class RefreshTokenRequestValidator : AbstractValidator<RefreshTokenRequest>
{
    public RefreshTokenRequestValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty().WithMessage("Refresh token is required.");
    }
}

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().WithMessage("Current password is required.");
        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .MinimumLength(8).WithMessage("New password must be at least 8 characters.")
            .MaximumLength(128)
            .Matches("[A-Z]").WithMessage("New password must include an uppercase letter.")
            .Matches("[a-z]").WithMessage("New password must include a lowercase letter.")
            .Matches("[0-9]").WithMessage("New password must include a number.")
            .NotEqual(x => x.CurrentPassword).WithMessage("New password must differ from current password.");
    }
}

public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator()
    {
        RuleFor(x => x.Identifier).NotEmpty().WithMessage("Enter your registered email or phone number.").MaximumLength(200);
    }
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Token).NotEmpty().WithMessage("Reset token is required.");
        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .MinimumLength(8).WithMessage("New password must be at least 8 characters.")
            .MaximumLength(128)
            .Matches("[A-Z]").WithMessage("New password must include an uppercase letter.")
            .Matches("[a-z]").WithMessage("New password must include a lowercase letter.")
            .Matches("[0-9]").WithMessage("New password must include a number.");
    }
}

public sealed class AdminCreateUserRequestValidator : AbstractValidator<AdminCreateUserRequest>
{
    public AdminCreateUserRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.Email) || !string.IsNullOrWhiteSpace(x.Phone))
            .WithMessage("Provide at least an email address or a phone number.");
        When(x => !string.IsNullOrWhiteSpace(x.Email), () =>
        {
            RuleFor(x => x.Email!).EmailAddress().MaximumLength(200);
        });
        When(x => !string.IsNullOrWhiteSpace(x.Phone), () =>
        {
            RuleFor(x => x.Phone!).MaximumLength(25);
        });
        RuleFor(x => x.TemporaryPassword).NotEmpty().MinimumLength(8).MaximumLength(128);
        RuleFor(x => x.RoleCodes)
            .NotEmpty().WithMessage("Assign at least one role.")
            .Must(codes => codes.All(c => RoleCodes.All.Contains(c, StringComparer.OrdinalIgnoreCase)))
            .WithMessage("One or more role codes are invalid.");
    }
}
