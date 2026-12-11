namespace TaskManagement.IntegrationTests.Infrastructure;

/// <summary>Factory with a default admin configured (test-only values, never real credentials).</summary>
public sealed class SeedAdminApiFactory() : TestApiFactory(new Dictionary<string, string?>
{
    ["Cors:AllowedOrigins:0"] = AllowedOrigin,
    ["SeedAdmin:FullName"] = "Test Admin",
    ["SeedAdmin:Email"] = SeedAdminApiFactory.AdminEmail,
    ["SeedAdmin:UserName"] = "testadmin",
    ["SeedAdmin:Password"] = SeedAdminApiFactory.AdminPassword,
})
{
    public const string AdminEmail = "Admin@Example.test";
    public const string AdminPassword = "Test-only-P@ssw0rd!";
}

/// <summary>Factory with a half-filled SeedAdmin section: the application must refuse to start.</summary>
public sealed class InvalidSeedAdminApiFactory() : TestApiFactory(new Dictionary<string, string?>
{
    ["Cors:AllowedOrigins:0"] = AllowedOrigin,
    ["SeedAdmin:Email"] = "admin@example.test",
});
