using System.ComponentModel.DataAnnotations;

namespace TaskManagement.Infrastructure.Options;

public sealed class DatabaseSettings
{
    public const string SectionName = "Database";
    public const string ConnectionStringName = "DefaultConnection";

    /// <summary>Read from <c>ConnectionStrings:DefaultConnection</c> (user-secrets / environment variables).</summary>
    [Required(ErrorMessage = "ConnectionStrings:DefaultConnection is required.")]
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Apply EF Core migrations at startup. Only for development and tests; production runs migrations in deployment.</summary>
    public bool ApplyMigrationsOnStartup { get; set; }
}
