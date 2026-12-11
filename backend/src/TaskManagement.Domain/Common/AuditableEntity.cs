namespace TaskManagement.Domain.Common;

/// <summary>
/// Base type for persisted entities: a Guid key plus audit fields.
/// Audit values are filled automatically when changes are saved; application code never sets them.
/// </summary>
public abstract class AuditableEntity
{
    public Guid Id { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }
}
