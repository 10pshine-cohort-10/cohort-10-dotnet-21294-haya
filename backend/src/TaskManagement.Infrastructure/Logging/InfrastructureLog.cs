using Microsoft.Extensions.Logging;
using TaskManagement.Application.Users;
using TaskManagement.Domain.Enums;

namespace TaskManagement.Infrastructure.Logging;

internal static partial class InfrastructureLog
{
    [LoggerMessage(EventId = 2000, Level = LogLevel.Information, Message = "Applying database migrations")]
    public static partial void ApplyingMigrations(ILogger logger);

    [LoggerMessage(EventId = 2001, Level = LogLevel.Information, Message = "Default admin account created with user id {UserId}")]
    public static partial void AdminSeeded(ILogger logger, Guid userId);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Warning,
        Message = "No admin account exists and SeedAdmin is not configured; set it with user-secrets or environment variables")]
    public static partial void AdminSeedNotConfigured(ILogger logger);

    [LoggerMessage(EventId = 2003, Level = LogLevel.Warning,
        Message = "Default admin was not created because the configured e-mail or user name is already used")]
    public static partial void AdminSeedConflict(ILogger logger);

    [LoggerMessage(EventId = 2004, Level = LogLevel.Information,
        Message = "Default admin was created by another instance at the same time; nothing to do")]
    public static partial void AdminSeededByAnotherInstance(ILogger logger);

    // Security events (2100+). Only ids and IPs are logged: never passwords, tokens or the typed login name.
    [LoggerMessage(EventId = 2100, Level = LogLevel.Information, Message = "User {UserId} registered")]
    public static partial void UserRegistered(ILogger logger, Guid userId);

    [LoggerMessage(EventId = 2101, Level = LogLevel.Information, Message = "User {UserId} logged in from {ClientIp}")]
    public static partial void LoginSucceeded(ILogger logger, Guid userId, string clientIp);

    [LoggerMessage(EventId = 2102, Level = LogLevel.Warning,
        Message = "Failed login for unknown account from {ClientIp}")]
    public static partial void LoginFailedUnknownAccount(ILogger logger, string clientIp);

    [LoggerMessage(EventId = 2103, Level = LogLevel.Warning,
        Message = "Failed login for user {UserId} from {ClientIp} (failed attempts: {FailedCount})")]
    public static partial void LoginFailedWrongPassword(ILogger logger, Guid userId, string clientIp, int failedCount);

    [LoggerMessage(EventId = 2104, Level = LogLevel.Warning,
        Message = "User {UserId} is locked out until {LockoutEnd} after too many failed logins")]
    public static partial void AccountLockedOut(ILogger logger, Guid userId, DateTimeOffset lockoutEnd);

    [LoggerMessage(EventId = 2105, Level = LogLevel.Warning,
        Message = "Login attempt for locked-out user {UserId} from {ClientIp}")]
    public static partial void LoginWhileLockedOut(ILogger logger, Guid userId, string clientIp);

    [LoggerMessage(EventId = 2106, Level = LogLevel.Warning,
        Message = "Refresh token reuse detected for user {UserId}; session family {FamilyId} revoked")]
    public static partial void RefreshTokenReuseDetected(ILogger logger, Guid userId, Guid familyId);

    [LoggerMessage(EventId = 2107, Level = LogLevel.Information, Message = "User {UserId} logged out")]
    public static partial void LoggedOut(ILogger logger, Guid userId);

    [LoggerMessage(EventId = 2108, Level = LogLevel.Information,
        Message = "User {UserId} changed the password; {RevokedCount} sessions revoked")]
    public static partial void PasswordChanged(ILogger logger, Guid userId, int revokedCount);

    [LoggerMessage(EventId = 2109, Level = LogLevel.Warning,
        Message = "Failed password change for user {UserId}: current password is wrong")]
    public static partial void PasswordChangeFailed(ILogger logger, Guid userId);

    // Admin events (2110+).
    [LoggerMessage(EventId = 2110, Level = LogLevel.Warning,
        Message = "Admin {ActorUserId} changed the role of user {TargetUserId} from {OldRole} to {NewRole}")]
    public static partial void UserRoleChanged(
        ILogger logger, Guid actorUserId, Guid targetUserId, UserRole oldRole, UserRole newRole);

    [LoggerMessage(EventId = 2111, Level = LogLevel.Warning,
        Message = "Role change by {ActorUserId} for user {TargetUserId} rejected: {Reason}")]
    public static partial void RoleChangeRejected(
        ILogger logger, Guid actorUserId, Guid targetUserId, RoleChangeOutcome reason);

    [LoggerMessage(EventId = 2112, Level = LogLevel.Warning,
        Message = "Login for user {UserId} from {ClientIp} rejected: the password or lockout changed during the login")]
    public static partial void LoginRejectedCredentialsChanged(ILogger logger, Guid userId, string clientIp);
}
