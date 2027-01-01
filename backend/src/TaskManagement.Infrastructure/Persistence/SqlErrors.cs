using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace TaskManagement.Infrastructure.Persistence;

internal static class SqlErrors
{
    /// <summary>True when SQL Server rejected the save because of a unique index (errors 2601 and 2627).</summary>
    public static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };
}
