using TaskManagement.Api.Middleware;

namespace TaskManagement.Api.Extensions;

public static class HttpContextExtensions
{
    /// <summary>
    /// Client IP used for rate limiting and audit logs.
    /// Forwarded headers are not trusted here; a reverse proxy must be configured explicitly before deployment.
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
