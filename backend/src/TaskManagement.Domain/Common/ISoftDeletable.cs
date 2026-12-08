namespace TaskManagement.Domain.Common;

/// <summary>
/// Entities that are never physically removed. Deleting one only sets <see cref="IsDeleted"/>,
/// and deleted rows are hidden from normal queries.
/// </summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; set; }

    DateTimeOffset? DeletedAt { get; set; }

    Guid? DeletedBy { get; set; }
}
