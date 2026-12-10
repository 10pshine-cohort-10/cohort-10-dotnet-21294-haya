using Microsoft.Extensions.Logging;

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
}
