using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TaskManagement.Infrastructure.Persistence;

/// <summary>
/// Used only by the <c>dotnet ef</c> tool to create migrations. Creating a migration does not connect to a database;
/// <c>dotnet ef database update</c> uses the connection in TASKMANAGEMENT_DESIGN_CONNECTION, or local LocalDB.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    private const string LocalDbConnection =
        "Server=(localdb)\\MSSQLLocalDB;Database=TaskManagement;Trusted_Connection=True;TrustServerCertificate=True";

    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("TASKMANAGEMENT_DESIGN_CONNECTION") ?? LocalDbConnection;
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new AppDbContext(options);
    }
}
