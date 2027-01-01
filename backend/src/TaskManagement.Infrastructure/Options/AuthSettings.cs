using System.ComponentModel.DataAnnotations;

namespace TaskManagement.Infrastructure.Options;

/// <summary>Account lockout and session lifetime. Bound from the "Auth" configuration section.</summary>
public sealed class AuthSettings
{
    public const string SectionName = "Auth";

    /// <summary>Failed logins in a row before the account is locked.</summary>
    [Range(3, 20)]
    public int MaxFailedAccessAttempts { get; init; } = 5;

    [Range(1, 1_440)]
    public int LockoutMinutes { get; init; } = 15;

    /// <summary>
    /// Absolute lifetime of a login session. Rotation does not extend it, so a stolen refresh token
    /// cannot keep a session alive forever.
    /// </summary>
    [Range(1, 30)]
    public int RefreshTokenDays { get; init; } = 7;
}
