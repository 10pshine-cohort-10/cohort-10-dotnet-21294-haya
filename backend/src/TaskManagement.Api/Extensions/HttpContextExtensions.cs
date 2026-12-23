using TaskManagement.Api.Middleware;

namespace TaskManagement.Api.Extensions;

public static class HttpContextExtensions
{
    /// <summary>
    /// Client IP used for rate limiting and audit logs.
    /// Forwarded headers are only applied for proxies listed in the "ReverseProxy" configuration section.
    /// </summary>
    public static string GetClientIp(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }

    public static string? GetCorrelationId(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Items.TryGetValue(CorrelationIdMiddleware.ItemKey, out var value) ? value as string : null;
    }
}
