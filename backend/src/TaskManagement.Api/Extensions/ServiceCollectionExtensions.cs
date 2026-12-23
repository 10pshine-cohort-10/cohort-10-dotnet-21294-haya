using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Serilog;
using TaskManagement.Api.ErrorHandling;
using TaskManagement.Api.Logging;
using TaskManagement.Api.Options;
using TaskManagement.Api.Security;
using TaskManagement.Application;
using TaskManagement.Application.Abstractions;
using TaskManagement.Infrastructure;

namespace TaskManagement.Api.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>Maximum request body size (1 MB). The API only accepts small JSON payloads.</summary>
    public const long MaxRequestBodySizeBytes = 1_048_576;

    public static WebApplicationBuilder AddApiLogging(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // preserveStaticLogger keeps the bootstrap logger separate, so several hosts
        // (e.g. integration tests) can run in the same process.
        builder.Services.AddSerilog(
            (services, loggerConfiguration) => loggerConfiguration
                .ReadFrom.Configuration(builder.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext(),
            preserveStaticLogger: true);

        return builder;
    }

    public static WebApplicationBuilder ConfigureKestrelLimits(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = MaxRequestBodySizeBytes;
        });

        return builder;
    }

    public static IServiceCollection AddApiServices(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddControllers()
            .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
            options.AddOperationTransformer<BearerSecurityRequirementTransformer>();
        });
        services.AddHealthChecks();

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddApplication();
        services.AddInfrastructure();

        services.AddApiProblemDetails();
        services.AddApiCors(configuration);
        services.AddApiRateLimiting(configuration);
        services.AddApiForwardedHeaders();

        services.AddApiAuthentication();

        return services;
    }

    private static IServiceCollection AddApiAuthentication(this IServiceCollection services)
    {
        services.AddOptions<JwtSettings>()
            .BindConfiguration(JwtSettings.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.AddSingleton<IConfigureOptions<JwtBearerOptions>, ConfigureJwtBearerOptions>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Secure by default: every endpoint requires a logged-in user unless it is explicitly [AllowAnonymous].
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(AuthorizationPolicies.AdminOnly, AuthorizationPolicies.CreateAdminOnlyPolicy());

        // Scoped: the handler reads the database through the request's DbContext.
        services.AddScoped<IAuthorizationHandler, ActiveAdminHandler>();

        return services;
    }

    private static IServiceCollection AddApiProblemDetails(this IServiceCollection services)
    {
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                var httpContext = context.HttpContext;
                context.ProblemDetails.Instance = httpContext.Request.Path;
                context.ProblemDetails.Extensions["traceId"] =
                    Activity.Current?.Id ?? httpContext.TraceIdentifier;

                var correlationId = httpContext.GetCorrelationId();
                if (correlationId is not null)
                {
                    context.ProblemDetails.Extensions["correlationId"] = correlationId;
                }
            };
        });

        // Must be registered after AddProblemDetails/AddControllers: used only when the built-in writers decline.
        services.AddSingleton<IProblemDetailsWriter, JsonFallbackProblemDetailsWriter>();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        return services;
    }

    internal static IServiceCollection AddApiForwardedHeaders(this IServiceCollection services)
    {
        services.AddOptions<ReverseProxySettings>()
            .BindConfiguration(ReverseProxySettings.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<ReverseProxySettings>>((options, proxySettings) =>
            {
                var settings = proxySettings.Value;
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                // Only the configured proxy is trusted (the framework default would trust loopback),
                // and only its own entry is read, so a client cannot prepend a fake address.
                options.KnownProxies.Clear();
                options.KnownIPNetworks.Clear();
                options.ForwardLimit = 1;
                foreach (var proxy in settings.KnownProxies)
                {
                    options.KnownProxies.Add(IPAddress.Parse(proxy));
                }

                foreach (var network in settings.KnownNetworks)
                {
                    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
                }
            });

        return services;
    }

    private static IServiceCollection AddApiCors(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CorsSettings>()
            .Bind(configuration.GetSection(CorsSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddCors();
        services.AddSingleton<IConfigureOptions<CorsOptions>, ConfigureCorsPolicy>();
        return services;
    }

    private static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitingSettings>()
            .Bind(configuration.GetSection(RateLimitingSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
            {
                var settings = GetRateLimitingSettings(httpContext);
                return RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.GetClientIp(),
                    _ => CreateFixedWindow(settings.GlobalPermitLimit, settings.GlobalWindowSeconds));
            });

            options.AddPolicy(RateLimitPolicies.Auth, httpContext =>
            {
                var settings = GetRateLimitingSettings(httpContext);
                return RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.GetClientIp(),
                    _ => CreateFixedWindow(settings.AuthPermitLimit, settings.AuthWindowSeconds));
            });

            options.AddPolicy(RateLimitPolicies.Session, httpContext =>
            {
                var settings = GetRateLimitingSettings(httpContext);
                return RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.GetClientIp(),
                    _ => CreateFixedWindow(settings.SessionPermitLimit, settings.SessionWindowSeconds));
            });

            options.OnRejected = WriteRateLimitRejectionAsync;
        });

        return services;
    }

    private static RateLimitingSettings GetRateLimitingSettings(HttpContext httpContext) =>
        httpContext.RequestServices.GetRequiredService<IOptions<RateLimitingSettings>>().Value;

    private static FixedWindowRateLimiterOptions CreateFixedWindow(int permitLimit, int windowSeconds) => new()
    {
        PermitLimit = permitLimit,
        Window = TimeSpan.FromSeconds(windowSeconds),
        QueueLimit = 0,
        AutoReplenishment = true,
    };

    private static async ValueTask WriteRateLimitRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var httpContext = context.HttpContext;

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            httpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        var logger = httpContext.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("TaskManagement.Api.RateLimiting");
        ApiLog.RateLimitExceeded(
            logger,
            httpContext.GetClientIp(),
            httpContext.Request.Method,
            httpContext.Request.Path.Value ?? string.Empty);

        var problemDetailsService = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too many requests. Please try again later.",
            },
        });
    }

    private sealed class ConfigureCorsPolicy(IOptions<CorsSettings> corsSettings) : IConfigureOptions<CorsOptions>
    {
        public void Configure(CorsOptions options) =>
            options.AddPolicy(CorsSettings.PolicyName, policy => policy
                .WithOrigins([.. corsSettings.Value.AllowedOrigins])
                .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
                .WithHeaders("Content-Type", "Authorization", "X-Requested-With", "X-Correlation-ID", "If-Match")
                .WithExposedHeaders("X-Correlation-ID", "Retry-After", "ETag")
                .AllowCredentials()
                .SetPreflightMaxAge(TimeSpan.FromMinutes(10)));
    }
}
