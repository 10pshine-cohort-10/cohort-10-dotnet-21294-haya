using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using TaskManagement.Api.Logging;

namespace TaskManagement.Api.ErrorHandling;

/// <summary>
/// Converts unhandled exceptions into RFC 7807 ProblemDetails responses.
/// Exception details are logged but never returned to the client.
/// </summary>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>Non-standard status used when the client closed the connection.</summary>
    internal const int ClientClosedRequest = 499;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        var method = httpContext.Request.Method;
        var path = httpContext.Request.Path.Value ?? string.Empty;

        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            ApiLog.RequestCancelled(logger, method, path);
            httpContext.Response.StatusCode = ClientClosedRequest;
            return true;
        }

        var (statusCode, title) = Map(exception);

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            ApiLog.UnhandledException(logger, exception, method, path);
        }
        else
        {
            ApiLog.RequestFailed(logger, method, path, statusCode, exception.GetType().Name);
        }

        httpContext.Response.StatusCode = statusCode;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = statusCode,
                Title = title,
            },
        });
    }

    internal static (int StatusCode, string Title) Map(Exception exception) => exception switch
    {
        BadHttpRequestException badRequest => (badRequest.StatusCode, "The request is invalid."),
        _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred. Please try again later."),
    };
}
