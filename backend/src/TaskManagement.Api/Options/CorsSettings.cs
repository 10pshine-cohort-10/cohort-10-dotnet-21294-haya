using System.ComponentModel.DataAnnotations;

namespace TaskManagement.Api.Options;

/// <summary>
/// Origins allowed to call the API from a browser. Bound from the "Cors" configuration section.
/// The application refuses to start when no valid origin is configured (fail closed).
/// </summary>
public sealed class CorsSettings : IValidatableObject
{
    public const string SectionName = "Cors";
    public const string PolicyName = "Frontend";

    public IReadOnlyList<string> AllowedOrigins { get; init; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (AllowedOrigins is null || AllowedOrigins.Count == 0)
        {
            yield return new ValidationResult(
                "At least one CORS origin must be configured.",
                [nameof(AllowedOrigins)]);
            yield break;
        }

        foreach (var origin in AllowedOrigins)
        {
            if (!IsValidOrigin(origin))
            {
                yield return new ValidationResult(
                    $"'{origin}' is not a valid CORS origin. Use an absolute http(s) origin without a path, e.g. https://app.example.com.",
                    [nameof(AllowedOrigins)]);
            }
        }
    }

    internal static bool IsValidOrigin(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin) || origin.Contains('*', StringComparison.Ordinal))
        {
            return false;
        }

        return Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && uri.AbsolutePath == "/"
            && string.IsNullOrEmpty(uri.Query)
            && string.IsNullOrEmpty(uri.Fragment)
            && !origin.EndsWith('/')
            && string.IsNullOrEmpty(uri.UserInfo)
            // Must be exactly what a browser sends in the Origin header, e.g. no explicit default port (:443 / :80).
            && string.Equals(uri.GetLeftPart(UriPartial.Authority), origin, StringComparison.OrdinalIgnoreCase);
    }
}
