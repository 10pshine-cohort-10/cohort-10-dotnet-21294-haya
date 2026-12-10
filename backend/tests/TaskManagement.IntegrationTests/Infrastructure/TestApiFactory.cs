using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace TaskManagement.IntegrationTests.Infrastructure;

/// <summary>
/// Starts the real API in memory with the "Testing" environment.
/// Settings can be overridden per factory, and a few test-only controllers are added.
/// </summary>
public class TestApiFactory : WebApplicationFactory<Program>
{
    public const string AllowedOrigin = "https://frontend.test";

    private readonly IReadOnlyDictionary<string, string?> _settings;

    public TestApiFactory()
        : this(new Dictionary<string, string?>
        {
            ["Cors:AllowedOrigins:0"] = AllowedOrigin,
        })
    {
    }

    protected TestApiFactory(IReadOnlyDictionary<string, string?> settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        foreach (var (key, value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
            services.AddControllers().AddApplicationPart(typeof(TestApiFactory).Assembly));
    }
}

/// <summary>Factory with a very small global rate limit to test throttling.</summary>
public sealed class LowRateLimitApiFactory() : TestApiFactory(new Dictionary<string, string?>
{
    ["Cors:AllowedOrigins:0"] = AllowedOrigin,
    ["RateLimiting:GlobalPermitLimit"] = "2",
    ["RateLimiting:GlobalWindowSeconds"] = "60",
});

/// <summary>
/// Factory without a usable CORS origin: the application must refuse to start.
/// The origin is overridden with an empty value so an origin inherited from environment variables cannot leak in.
/// </summary>
public sealed class MissingCorsApiFactory() : TestApiFactory(new Dictionary<string, string?>
{
    ["Cors:AllowedOrigins:0"] = string.Empty,
});
