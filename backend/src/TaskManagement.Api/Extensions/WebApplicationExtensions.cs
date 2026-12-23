using Microsoft.Extensions.Options;
using Serilog;
using TaskManagement.Api.Middleware;
using TaskManagement.Api.Options;

namespace TaskManagement.Api.Extensions;

public static class WebApplicationExtensions
{
    public const string HealthPath = "/health";

    public static WebApplication UseApiPipeline(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // Behind a configured reverse proxy, take the client IP and scheme from its headers before anything
        // (logging, rate limiting, HTTPS redirection) reads them. The middleware is skipped when no proxy is
        // configured, because with empty proxy lists ASP.NET Core would accept forwarded headers from anyone.
        if (app.Services.GetRequiredService<IOptions<ReverseProxySettings>>().Value.IsEnabled)
        {
            app.UseForwardedHeaders();
        }

        // Order matters: headers and correlation id first so that every response
        // (including errors) gets them and every log line carries the correlation id.
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseSerilogRequestLogging(options =>
        {
            // Use the configured application logger (not the static bootstrap logger).
            options.Logger = app.Services.GetRequiredService<Serilog.ILogger>();
            options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
            {
                diagnosticContext.Set("ClientIp", httpContext.GetClientIp());
                diagnosticContext.Set("UserId", httpContext.User.FindFirst("sub")?.Value ?? "anonymous");
            };
        });

        app.UseExceptionHandler();
        app.UseStatusCodePages();

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseHttpsRedirection();

        if (app.Environment.IsDevelopment())
        {
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/openapi/v1.json", "TaskManagement API v1");
                options.DocumentTitle = "TaskManagement API";
            });
        }

        app.UseRouting();
        app.UseCors(CorsSettings.PolicyName);
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();

        return app;
    }

    public static WebApplication MapApiEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapHealthChecks(HealthPath)
            .AllowAnonymous()
            .DisableRateLimiting();

        app.MapControllers();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi().AllowAnonymous();
        }

        return app;
    }
}
