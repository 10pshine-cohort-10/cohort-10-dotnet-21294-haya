using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace TaskManagement.Api.ErrorHandling;

/// <summary>
/// Last-resort ProblemDetails writer. The built-in writers only respond when the client accepts JSON;
/// this one writes <c>application/problem+json</c> for any Accept header, so every error response
/// still carries a body with traceId and correlationId (RFC 7807).
/// Registered after the built-in writers, so it is only used when they decline.
/// </summary>
internal sealed class JsonFallbackProblemDetailsWriter(IOptions<ProblemDetailsOptions> options) : IProblemDetailsWriter
{
    private const string ProblemJsonContentType = "application/problem+json";

    public bool CanWrite(ProblemDetailsContext context) => true;

    public ValueTask WriteAsync(ProblemDetailsContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var httpContext = context.HttpContext;
        var problemDetails = context.ProblemDetails;

        problemDetails.Status ??= httpContext.Response.StatusCode;
        problemDetails.Title ??= ReasonPhrases.GetReasonPhrase(problemDetails.Status.Value);
        options.Value.CustomizeProblemDetails?.Invoke(context);

        httpContext.Features.Get<IHttpResponseFeature>()?.Headers.Remove("Content-Type");
        return new ValueTask(httpContext.Response.WriteAsJsonAsync(
            problemDetails,
            options: null,
            contentType: ProblemJsonContentType,
            cancellationToken: httpContext.RequestAborted));
    }
}
