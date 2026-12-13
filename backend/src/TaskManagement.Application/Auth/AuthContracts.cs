using TaskManagement.Domain.Enums;

namespace TaskManagement.Application.Auth;

/// <summary>Self-registration. The role is never taken from the request: new accounts are always <see cref="UserRole.User"/>.</summary>
public sealed record RegisterRequest(string FullName, string Email, string UserName, string Password);

/// <summary>Login with either the user name or the e-mail address.</summary>
public sealed record LoginRequest(string UserNameOrEmail, string Password);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record UserProfile(Guid Id, string FullName, string Email, string UserName, UserRole Role);

/// <summary>A signed, short-lived access token (JWT).</summary>
public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>
/// Result of a successful login or refresh. The refresh token is the raw value for the HttpOnly cookie;
/// it is never returned in a response body and only its hash is stored.
/// </summary>
public sealed record AuthSession(
    AccessToken AccessToken,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    UserProfile User);
