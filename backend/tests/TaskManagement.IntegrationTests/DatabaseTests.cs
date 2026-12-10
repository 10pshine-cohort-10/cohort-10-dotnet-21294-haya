using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TaskManagement.Domain.Entities;
using TaskManagement.Domain.Enums;
using TaskManagement.Infrastructure.Persistence;
using TaskManagement.Infrastructure.Persistence.Seeding;
using TaskManagement.IntegrationTests.Infrastructure;

namespace TaskManagement.IntegrationTests;

public class DatabaseTests(TestApiFactory factory) : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _factory = factory.WithStartedServer();

    [Fact]
    public async Task Migrations_AreApplied_AndDefaultCategoriesSeeded()
    {
        await using var db = _factory.CreateRawDbContext();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        // Checked by seed id, so categories added by other tests in this class do not matter.
        var seedIds = DefaultCategories.All.Select(c => c.Id).ToList();
        var names = await db.Categories
            .Where(c => seedIds.Contains(c.Id))
            .Select(c => c.Name)
            .OrderBy(n => n)
            .ToListAsync();
        Assert.Equal(["Personal", "Study", "Work"], names);
    }

    [Fact]
    public async Task Delete_IsSoft_AndFilledWithAuditData()
    {
        var owner = await CreateUserAsync();
        Guid taskId;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var task = new TaskItem { Title = "Write report", CreatedById = owner.Id };
            db.Tasks.Add(task);
            await db.SaveChangesAsync();
            taskId = task.Id;

            Assert.NotEqual(default, task.CreatedAt);
            Assert.NotEmpty(task.RowVersion);

            db.Tasks.Remove(task);
            await db.SaveChangesAsync();
        }

        await using var raw = _factory.CreateRawDbContext();

        // Hidden from normal queries...
        Assert.False(await raw.Tasks.AnyAsync(t => t.Id == taskId));

        // ...but the row still exists, flagged as deleted.
        var stored = await raw.Tasks.IgnoreQueryFilters().SingleAsync(t => t.Id == taskId);
        Assert.True(stored.IsDeleted);
        Assert.NotNull(stored.DeletedAt);
    }

    [Fact]
    public async Task ConcurrentUpdates_AreDetected_ByRowVersion()
    {
        var owner = await CreateUserAsync();
        var task = new TaskItem { Title = "Original", CreatedById = owner.Id };
        await using (var setup = _factory.CreateRawDbContext())
        {
            setup.Tasks.Add(task);
            await setup.SaveChangesAsync();
        }

        await using var first = _factory.CreateRawDbContext();
        await using var second = _factory.CreateRawDbContext();
        var firstCopy = await first.Tasks.SingleAsync(t => t.Id == task.Id);
        var secondCopy = await second.Tasks.SingleAsync(t => t.Id == task.Id);

        firstCopy.Title = "First edit";
        await first.SaveChangesAsync();

        secondCopy.Title = "Second edit";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task Email_IsUnique()
    {
        var existing = await CreateUserAsync();

        await using var db = _factory.CreateRawDbContext();
        db.Users.Add(NewUser(existing.Email, "another" + Guid.NewGuid().ToString("N")[..8]));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task DeletedCategoryName_CanBeReused()
    {
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var category = new Category { Name = "Temporary" };
            db.Categories.Add(category);
            await db.SaveChangesAsync();

            db.Categories.Remove(category);
            await db.SaveChangesAsync();

            db.Categories.Add(new Category { Name = "Temporary" });
            await db.SaveChangesAsync();
        }

        await using var raw = _factory.CreateRawDbContext();
        Assert.Equal(2, await raw.Categories.IgnoreQueryFilters().CountAsync(c => c.Name == "Temporary"));
    }

    [Fact]
    public async Task NoAdmin_IsCreated_WhenSeedAdminIsNotConfigured()
    {
        await using var raw = _factory.CreateRawDbContext();

        Assert.False(await raw.Users.AnyAsync(u => u.Role == UserRole.Admin));
    }

    private async Task<User> CreateUserAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var user = NewUser($"user{suffix}@example.test", $"user{suffix}");

        await using var db = _factory.CreateRawDbContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static User NewUser(string email, string userName) => new()
    {
        FullName = "Test User",
        Email = email,
        NormalizedEmail = User.Normalize(email),
        UserName = userName,
        NormalizedUserName = User.Normalize(userName),
        PasswordHash = "not-a-real-hash",
    };
}

public class AdminSeedingTests(SeedAdminApiFactory factory) : IClassFixture<SeedAdminApiFactory>
{
    private readonly SeedAdminApiFactory _factory = factory.WithStartedServer();

    [Fact]
    public async Task DefaultAdmin_IsCreatedOnce_WithHashedPassword()
    {
        await using var raw = _factory.CreateRawDbContext();
        var admins = await raw.Users.Where(u => u.Role == UserRole.Admin).ToListAsync();

        var admin = Assert.Single(admins);
        Assert.Equal(User.Normalize(SeedAdminApiFactory.AdminEmail), admin.NormalizedEmail);
        Assert.NotEqual(SeedAdminApiFactory.AdminPassword, admin.PasswordHash);
        Assert.DoesNotContain(SeedAdminApiFactory.AdminPassword, admin.PasswordHash, StringComparison.Ordinal);

        var verification = new PasswordHasher<User>().VerifyHashedPassword(admin, admin.PasswordHash, SeedAdminApiFactory.AdminPassword);
        Assert.Equal(PasswordVerificationResult.Success, verification);
    }

    [Fact]
    public async Task Seeding_IsIdempotent()
    {
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var initializer = scope.ServiceProvider.GetServices<Microsoft.Extensions.Hosting.IHostedService>()
                .Single(s => s.GetType().Name == "DatabaseInitializer");
            await initializer.StartAsync(CancellationToken.None);
        }

        await using var raw = _factory.CreateRawDbContext();
        Assert.Equal(1, await raw.Users.CountAsync(u => u.Role == UserRole.Admin));
    }
}

public class InvalidSeedAdminTests
{
    [Fact]
    public async Task Startup_Fails_WhenSeedAdminIsHalfConfigured()
    {
        await using var factory = new InvalidSeedAdminApiFactory();

        var exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("SeedAdmin", exception.Message, StringComparison.Ordinal);
    }
}
