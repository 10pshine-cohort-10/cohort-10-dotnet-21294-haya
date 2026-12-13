using System.Net.Mail;
using FluentValidation;
using TaskManagement.Domain.Entities;

namespace TaskManagement.Application.Auth;

internal static class AuthValidationRules
{
    public const string UserNamePattern = @"\A[A-Za-z0-9._-]+\z";
    public const int UserNameMinLength = 3;

    public static IRuleBuilderOptions<T, string> StrongPassword<T>(this IRuleBuilder<T, string> rule) =>
        rule
            .NotEmpty().WithMessage("Password is required.")
            .Length(PasswordRules.MinLength, PasswordRules.MaxLength)
            .WithMessage($"Password must be between {PasswordRules.MinLength} and {PasswordRules.MaxLength} characters.")
            .Must(p => p is null || !string.IsNullOrWhiteSpace(p)).WithMessage("Password cannot be only spaces.")
            .Must(p => p is null || PasswordRules.HasEnoughDistinctCharacters(p))
            .WithMessage($"Password must contain at least {PasswordRules.MinDistinctCharacters} different characters.")
            .Must(p => p is null || !PasswordRules.IsCommon(p)).WithMessage("This password is too common. Choose another one.");

    public static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Any(char.IsWhiteSpace))
        {
            return false;
        }

        // MailAddress also accepts display-name forms such as "Name <a@b.com>"; require the bare address.
        return MailAddress.TryCreate(email, out var address)
            && string.Equals(address.Address, email, StringComparison.Ordinal)
            && address.Host.Contains('.', StringComparison.Ordinal);
    }

    public static bool HasNoControlCharacters(string? value) => value is null || !value.Any(char.IsControl);
}

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(r => r.FullName)
            .NotEmpty().WithMessage("Full name is required.")
            .Must(n => n is null || n.Trim().Length <= User.FullNameMaxLength)
            .WithMessage($"Full name must be at most {User.FullNameMaxLength} characters.")
            .Must(AuthValidationRules.HasNoControlCharacters).WithMessage("Full name contains invalid characters.");

        RuleFor(r => r.Email)
            .NotEmpty().WithMessage("E-mail is required.")
            .MaximumLength(User.EmailMaxLength)
            .Must(AuthValidationRules.IsValidEmail).WithMessage("E-mail address is not valid.");

        RuleFor(r => r.UserName)
            .NotEmpty().WithMessage("User name is required.")
            .Length(AuthValidationRules.UserNameMinLength, User.UserNameMaxLength)
            .Matches(AuthValidationRules.UserNamePattern)
            .WithMessage("User name may only contain letters, digits, '.', '_' and '-'.");

        RuleFor(r => r.Password)
            .StrongPassword()
            .Must((request, password) => password is null
                || !PasswordRules.ContainsPersonalInfo(password, request.UserName, request.Email))
            .WithMessage("Password must not contain your user name or e-mail.");
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        // No password policy here: it would reveal the policy and lock out users with older passwords.
        RuleFor(r => r.UserNameOrEmail)
            .NotEmpty().WithMessage("User name or e-mail is required.")
            .MaximumLength(User.EmailMaxLength);

        RuleFor(r => r.Password)
            .NotEmpty().WithMessage("Password is required.")
            .MaximumLength(PasswordRules.MaxLength);
    }
}

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(r => r.CurrentPassword)
            .NotEmpty().WithMessage("Current password is required.")
            .MaximumLength(PasswordRules.MaxLength);

        RuleFor(r => r.NewPassword)
            .StrongPassword()
            .NotEqual(r => r.CurrentPassword).WithMessage("New password must be different from the current password.");
    }
}
