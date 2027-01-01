using System.ComponentModel.DataAnnotations;
using System.Text;

namespace TaskManagement.Api.Options;

/// <summary>
/// Access token (JWT) settings. Bound from the "Jwt" section. The signing key must come from user-secrets
/// (development) or an environment variable / secret store (other environments), never from appsettings files.
/// </summary>
public sealed class JwtSettings : IValidatableObject
{
    public const string SectionName = "Jwt";

    /// <summary>HMAC-SHA256 needs a key of at least 256 bits.</summary>
    public const int MinSigningKeyBytes = 32;

    [Required]
    public string Issuer { get; init; } = string.Empty;

    [Required]
    public string Audience { get; init; } = string.Empty;

    public string SigningKey { get; init; } = string.Empty;

    /// <summary>Short lifetime limits the damage of a leaked access token.</summary>
    [Range(1, 60)]
    public int AccessTokenMinutes { get; init; } = 15;

    public byte[] GetSigningKeyBytes() => Encoding.UTF8.GetBytes(SigningKey);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // The key itself is never included in the message.
        if (string.IsNullOrWhiteSpace(SigningKey))
        {
            yield return new ValidationResult(
                "Jwt:SigningKey is missing. Set it with user-secrets or an environment variable.",
                [nameof(SigningKey)]);
        }
        else if (Encoding.UTF8.GetByteCount(SigningKey) < MinSigningKeyBytes)
        {
            yield return new ValidationResult(
                $"Jwt:SigningKey must be at least {MinSigningKeyBytes} bytes long.",
                [nameof(SigningKey)]);
        }
    }
}
