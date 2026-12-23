using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskManagement.Infrastructure.Persistence;

namespace TaskManagement.IntegrationTests.Infrastructure;

/// <summary>
/// Starts the real API in memory with the "Testing" environment against its own SQL Server test database
/// (created by the migrations at startup and dropped when the factory is disposed).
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

    public string ConnectionString { get; } = TestDatabase.CreateConnectionString();

    /// <summary>Lets a test make the next database commit lose its acknowledgement.</summary>
    public CommitFailureInjector CommitFailures { get; } = new();

    /// <summary>Random JWT signing key per factory, so no real key is ever stored in the repository.</summary>
    public string JwtSigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
        builder.UseSetting("Database:ApplyMigrationsOnStartup", "true");

        // Clear values that could be inherited from environment variables; factories opt in explicitly.
        foreach (var key in new[] { "FullName", "Email", "UserName", "Password" })
        {
            builder.UseSetting($"SeedAdmin:{key}", string.Empty);
        }

        // Issuer and audience are pinned too, so inherited Jwt__Issuer / Jwt__Audience variables cannot break test tokens.
        builder.UseSetting("Jwt:SigningKey", JwtSigningKey);
        builder.UseSetting("Jwt:Issuer", TestTokens.Issuer);
        builder.UseSetting("Jwt:Audience", TestTokens.Audience);

        // Auth tests send many logins from the same address; the auth limit itself is tested with its own factory.
        builder.UseSetting("RateLimiting:AuthPermitLimit", "1000");
        builder.UseSetting("RateLimiting:SessionPermitLimit", "1000");
        builder.UseSetting("RateLimiting:GlobalPermitLimit", "10000");

        foreach (var (key, value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddControllers().AddApplicationPart(typeof(TestApiFactory).Assembly);
            services.ConfigureDbContext<AppDbContext>((_, options) => options.AddInterceptors(CommitFailures));
        });
    }

    /// <summary>A DbContext without the API's interceptors, for arranging and checking raw data.</summary>
    public AppDbContext CreateRawDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(ConnectionString).Options);

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        await using var dbContext = CreateRawDbContext();
        await dbContext.Database.EnsureDeletedAsync();

        GC.SuppressFinalize(this);
    }
}

/// <summary>Factory with a very small global rate limit to test throttling.</summary>
public sealed class LowRateLimitApiFactory() : TestApiFactory(new Dictionary<string, string?>
{
    ["Cors:AllowedOrigins:0"] = AllowedOrigin,
    ["RateLimiting:GlobalPermitLimit"] = "2",
    ["RateLimiting:GlobalWindowSeconds"] = "60",
});

/// <summary>Factory with a very small limit on the authentication endpoints (brute-force protection).</summary>
public sealed class LowAuthRateLimitApiFactory() : TestApiFactory(new Dictionary<string, string?>
{
    ["Cors:AllowedOrigins:0"] = AllowedOrigin,
    ["RateLimiting:AuthPermitLimit"] = "3",
    ["RateLimiting:AuthWindowSeconds"] = "60",
});

/// <summary>Factory with a very small limit on the session endpoints (refresh, logout).</summary>
public sealed class LowSessionRateLimitApiFactory() : TestApiFactory(new Dictionary<string, string?>
{
    ["Cors:AllowedOrigins:0"] = AllowedOrigin,
    ["RateLimiting:SessionPermitLimit"] = "2",
    ["RateLimiting:SessionWindowSeconds"] = "60",
});

/// <summary>Factory whose JWT signing key is too short: the application must refuse to start.</summary>
public sealed class WeakJwtKeyApiFactory() : TestApiFactory(new Dictionary<string, string?>
{
    ["Cors:AllowedOrigins:0"] = AllowedOrigin,
    ["Jwt:SigningKey"] = "too-short-key",
});

/// <summary>Factory without a JWT signing key: the application must refuse to start.</summary>
public sealed class MissingJwtKeyApiFactory() : TestApiFactory(new Dictionary<string, string?>
{
    ["Cors:AllowedOrigins:0"] = AllowedOrigin,
    ["Jwt:SigningKey"] = string.Empty,
});

/// <summary>
/// Factory without a usable CORS origin: the application must refuse to start.
/// The origin is overridden with an empty value so an origin inherited from environment variables cannot leak in.
/// </summary>
public sealed class MissingCorsApiFactory() : TestApiFactory(new Dictionary<string, string?>
{
    ["Cors:AllowedOrigins:0"] = string.Empty,
});

public static class TestApiFactoryExtensions
{
    /// <summary>Starts the in-memory server, which runs migrations and seeding, and returns the factory.</summary>
    public static TFactory WithStartedServer<TFactory>(this TFactory factory)
        where TFactory : TestApiFactory
    {
        ArgumentNullException.ThrowIfNull(factory);
        _ = factory.Server;
        return factory;
    }
}
