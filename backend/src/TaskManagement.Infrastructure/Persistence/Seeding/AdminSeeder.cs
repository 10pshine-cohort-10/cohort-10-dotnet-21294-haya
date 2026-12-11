using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskManagement.Application.Abstractions;
using TaskManagement.Domain.Entities;
using TaskManagement.Domain.Enums;
using TaskManagement.Infrastructure.Logging;
using TaskManagement.Infrastructure.Options;

namespace TaskManagement.Infrastructure.Persistence.Seeding;

/// <summary>Creates the default admin once, only when no admin exists yet.</summary>
internal sealed class AdminSeeder(
    AppDbContext dbContext,
    IPasswordHasher passwordHasher,
    IOptions<SeedAdminSettings> settings,
    ILogger<AdminSeeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (await dbContext.Users.AnyAsync(u => u.Role == UserRole.Admin, cancellationToken))
        {
            return;
        }

        var admin = settings.Value;
        if (!admin.IsConfigured)
        {
            InfrastructureLog.AdminSeedNotConfigured(logger);
            return;
        }

        var normalizedEmail = User.Normalize(admin.Email!);
        var normalizedUserName = User.Normalize(admin.UserName!);

        // Never take over (or promote) an existing account automatically.
        if (await dbContext.Users.AnyAsync(
                u => u.NormalizedEmail == normalizedEmail || u.NormalizedUserName == normalizedUserName,
                cancellationToken))
        {
            InfrastructureLog.AdminSeedConflict(logger);
            return;
        }

        var user = new User
        {
            FullName = string.IsNullOrWhiteSpace(admin.FullName) ? "Administrator" : admin.FullName.Trim(),
            Email = admin.Email!.Trim(),
            NormalizedEmail = normalizedEmail,
            UserName = admin.UserName!.Trim(),
            NormalizedUserName = normalizedUserName,
            PasswordHash = passwordHasher.Hash(admin.Password!),
            Role = UserRole.Admin,
        };

        dbContext.Users.Add(user);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another instance may have created the admin at the same moment (unique index violation).
            // That is fine; any other database failure is still reported.
            dbContext.Entry(user).State = EntityState.Detached;
            if (!await dbContext.Users.AnyAsync(u => u.Role == UserRole.Admin, cancellationToken))
            {
                throw;
            }

            InfrastructureLog.AdminSeededByAnotherInstance(logger);
            return;
        }

        InfrastructureLog.AdminSeeded(logger, user.Id);
    }
}
