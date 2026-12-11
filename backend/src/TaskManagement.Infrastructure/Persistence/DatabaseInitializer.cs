using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskManagement.Infrastructure.Logging;
using TaskManagement.Infrastructure.Options;
using TaskManagement.Infrastructure.Persistence.Seeding;

namespace TaskManagement.Infrastructure.Persistence;

/// <summary>Runs once at startup: applies migrations (when enabled) and seeds the default admin.</summary>
internal sealed class DatabaseInitializer(
    IServiceScopeFactory scopeFactory,
    IOptions<DatabaseSettings> settings,
    ILogger<DatabaseInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        if (settings.Value.ApplyMigrationsOnStartup)
        {
            InfrastructureLog.ApplyingMigrations(logger);
            await services.GetRequiredService<AppDbContext>().Database.MigrateAsync(cancellationToken);
        }

        await services.GetRequiredService<AdminSeeder>().SeedAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
