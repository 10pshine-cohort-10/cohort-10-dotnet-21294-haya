using System.ComponentModel.DataAnnotations;
using TaskManagement.Domain.Entities;

namespace TaskManagement.Infrastructure.Options;

/// <summary>
/// Default admin account. Values come only from user-secrets (development) or environment variables
/// (other environments) — never from appsettings files in the repository.
/// </summary>
public sealed class SeedAdminSettings : IValidatableObject
{
    public const string SectionName = "SeedAdmin";
    public const int MinPasswordLength = 12;

    public string? FullName { get; set; }

    public string? Email { get; set; }

    public string? UserName { get; set; }

    public string? Password { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Email) &&
        !string.IsNullOrWhiteSpace(UserName) &&
        !string.IsNullOrWhiteSpace(Password);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var anyValue = !string.IsNullOrWhiteSpace(Email) ||
                       !string.IsNullOrWhiteSpace(UserName) ||
                       !string.IsNullOrWhiteSpace(Password);

        // Nothing configured is allowed (seeding is skipped); a half-filled section is a mistake.
        if (!anyValue)
        {
            yield break;
        }

        if (!IsConfigured)
        {
            yield return new ValidationResult(
                "SeedAdmin requires Email, UserName and Password together.",
                [nameof(Email), nameof(UserName), nameof(Password)]);
            yield break;
        }

        if (!new EmailAddressAttribute().IsValid(Email) || Email!.Length > User.EmailMaxLength)
        {
            yield return new ValidationResult("SeedAdmin:Email is not a valid e-mail address.", [nameof(Email)]);
        }

        if (!string.IsNullOrWhiteSpace(FullName) && FullName.Trim().Length > User.FullNameMaxLength)
        {
            yield return new ValidationResult("SeedAdmin:FullName is too long.", [nameof(FullName)]);
        }

        if (UserName!.Length > User.UserNameMaxLength)
        {
            yield return new ValidationResult("SeedAdmin:UserName is too long.", [nameof(UserName)]);
        }

        if (Password!.Length < MinPasswordLength)
        {
            // The value itself is never included in the message.
            yield return new ValidationResult(
                $"SeedAdmin:Password must be at least {MinPasswordLength} characters.",
                [nameof(Password)]);
        }
    }
}
