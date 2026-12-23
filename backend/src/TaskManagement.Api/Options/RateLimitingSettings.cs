using System.ComponentModel.DataAnnotations;

namespace TaskManagement.Api.Options;

/// <summary>
/// Fixed-window rate limits per client IP. Bound from the "RateLimiting" configuration section.
/// </summary>
public sealed class RateLimitingSettings
{
    public const string SectionName = "RateLimiting";

    /// <summary>Requests allowed per window for all endpoints.</summary>
    [Range(1, 100_000)]
    public int GlobalPermitLimit { get; init; } = 100;

    [Range(1, 3_600)]
    public int GlobalWindowSeconds { get; init; } = 60;

    /// <summary>Requests allowed per window for credential endpoints (login, register, change password).</summary>
    [Range(1, 1_000)]
    public int AuthPermitLimit { get; init; } = 5;

    [Range(1, 3_600)]
    public int AuthWindowSeconds { get; init; } = 60;

    /// <summary>
    /// Requests allowed per window for session endpoints (refresh, logout). Looser than <see cref="AuthPermitLimit"/>
    /// because every page load and every open tab refreshes, but still far below the global limit.
    /// </summary>
    [Range(1, 1_000)]
    public int SessionPermitLimit { get; init; } = 30;

    [Range(1, 3_600)]
    public int SessionWindowSeconds { get; init; } = 60;
}

public static class RateLimitPolicies
{
    /// <summary>Strict policy for authentication endpoints.</summary>
    public const string Auth = "auth";

    /// <summary>Policy for refresh and logout.</summary>
    public const string Session = "session";
}
