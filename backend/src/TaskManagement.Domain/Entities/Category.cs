using TaskManagement.Domain.Common;

namespace TaskManagement.Domain.Entities;

public class Category : AuditableEntity, ISoftDeletable
{
    public const int NameMaxLength = 50;

    public required string Name { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid? DeletedBy { get; set; }
}
