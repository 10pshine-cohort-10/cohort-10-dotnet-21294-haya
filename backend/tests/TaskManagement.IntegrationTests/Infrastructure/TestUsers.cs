using TaskManagement.Domain.Entities;
using TaskManagement.Domain.Enums;

namespace TaskManagement.IntegrationTests.Infrastructure;

/// <summary>Inserts users straight into the test database, so admin tests do not depend on the auth endpoints.</summary>
public static class TestUsers
{
    public static async Task<User> SeedAsync(
        this TestApiFactory factory,
        UserRole role = UserRole.User,
        string? fullName = null,
        bool isDeleted = false)
    {
        ArgumentNullException.ThrowIfNull(factory);

        // Starts the host first, so the migrations have been applied.
        factory.WithStartedServer();

        var userName = $"u_{Guid.NewGuid():N}"[..20];
        var email = $"{userName}@example.com";
        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = fullName ?? $"Test {userName}",
            Email = email,
            NormalizedEmail = User.Normalize(email),
            UserName = userName,
            NormalizedUserName = User.Normalize(userName),
            PasswordHash = "not-a-real-hash",
            Role = role,
            CreatedAt = DateTimeOffset.UtcNow,
            IsDeleted = isDeleted,
            DeletedAt = isDeleted ? DateTimeOffset.UtcNow : null,
        };

        await using var db = factory.CreateRawDbContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public static HttpClient CreateClientFor(this TestApiFactory factory, User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return factory.CreateAuthenticatedClient(user.Id, user.Role.ToString());
    }
}
