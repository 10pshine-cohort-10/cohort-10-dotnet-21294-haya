namespace TaskManagement.Api.Logging;

/// <summary>
/// Compile-time generated, structured log messages for the API layer.
/// User-controlled values are always passed as template arguments, never concatenated (prevents log injection).
/// </summary>
internal static partial class ApiLog
{
    [LoggerMessage(EventId = 1000, Level = LogLevel.Error,
        Message = "Unhandled exception while processing {Method} {Path}")]
    public static partial void UnhandledException(ILogger logger, Exception exception, string method, string path);

    [LoggerMessage(EventId = 1001, Level = LogLevel.Warning,
        Message = "Request {Method} {Path} failed with {StatusCode}: {ExceptionType}")]
    public static partial void RequestFailed(ILogger logger, string method, string path, int statusCode, string exceptionType);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Information,
        Message = "Request {Method} {Path} was cancelled by the client")]
    public static partial void RequestCancelled(ILogger logger, string method, string path);

    [LoggerMessage(EventId = 1100, Level = LogLevel.Warning,
        Message = "Rate limit exceeded for {ClientIp} on {Method} {Path}")]
    public static partial void RateLimitExceeded(ILogger logger, string clientIp, string method, string path);
}
