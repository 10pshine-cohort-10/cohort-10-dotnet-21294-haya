using Microsoft.Data.SqlClient;

namespace TaskManagement.IntegrationTests.Infrastructure;

/// <summary>
/// Builds a connection string for a new, uniquely named test database.
/// CI provides a SQL Server through TEST_SQL_CONNECTION; locally SQL Server LocalDB is used.
/// </summary>
internal static class TestDatabase
{
    private const string LocalDbServer =
        "Server=(localdb)\\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True";

    public static string CreateConnectionString()
    {
        var server = Environment.GetEnvironmentVariable("TEST_SQL_CONNECTION");
        var builder = new SqlConnectionStringBuilder(string.IsNullOrWhiteSpace(server) ? LocalDbServer : server)
        {
            InitialCatalog = $"TaskManagement_Tests_{Guid.NewGuid():N}",
        };

        return builder.ConnectionString;
    }
}
