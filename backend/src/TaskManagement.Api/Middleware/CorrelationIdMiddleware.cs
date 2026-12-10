using System.Text.RegularExpressions;
using Microsoft.Extensions.Primitives;
using Serilog.Context;

namespace TaskManagement.Api.Middleware;

/// <summary>
/// Reads a safe <c>X-Correlation-ID</c> from the request (or creates one), returns it in the response
/// and adds it to every log event written while the request is processed.
/// </summary>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-ID";
    public const string ItemKey = "CorrelationId";
    private const int MaxLength = 64;

    private readonly RequestDelegate _next = next ?? throw new ArgumentNullException(nameof(next));

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var correlationId = ResolveCorrelationId(context.Request.Headers[HeaderName]);
        context.Items[ItemKey] = correlationId;

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty(ItemKey, correlationId))
        {
            await _next(context);
        }
    }

    /// <summary>
    /// Reuses the incoming id only if it is a single, short value made of safe characters;
    /// otherwise generates a new one. This prevents log and header injection through the header.
    /// </summary>
    internal static string ResolveCorrelationId(StringValues incoming)
    {
        if (incoming.Count == 1 && IsValid(incoming[0]))
        {
            return incoming[0]!;
        }

        return Guid.NewGuid().ToString("N");
    }

    internal static bool IsValid(string? value) =>
        !string.IsNullOrEmpty(value)
        && value.Length <= MaxLength
        && SafeCharacters().IsMatch(value);

    // \z (not $): "$" would also accept a value that ends with a newline.
    [GeneratedRegex(@"\A[A-Za-z0-9._-]+\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex SafeCharacters();
}
