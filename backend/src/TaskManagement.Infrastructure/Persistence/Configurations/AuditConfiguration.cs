using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskManagement.Domain.Common;

namespace TaskManagement.Infrastructure.Persistence.Configurations;

internal static class AuditConfiguration
{
    /// <summary>Soft-delete column plus a global filter that hides deleted rows from every query.</summary>
    public static void ConfigureSoftDelete<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : class, ISoftDeletable
    {
        builder.HasQueryFilter(e => !e.IsDeleted);
    }
}
