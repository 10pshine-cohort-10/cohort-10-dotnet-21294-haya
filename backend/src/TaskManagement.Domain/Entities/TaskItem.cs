using TaskManagement.Domain.Common;
using TaskManagement.Domain.Enums;

namespace TaskManagement.Domain.Entities;

public class TaskItem : AuditableEntity, ISoftDeletable
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 2000;

    public required string Title { get; set; }

    public string? Description { get; set; }

    public TaskItemStatus Status { get; set; } = TaskItemStatus.Pending;

    public TaskPriority Priority { get; set; } = TaskPriority.Medium;

    public DateTimeOffset? DueDate { get; set; }

    public Guid? CategoryId { get; set; }

    public Category? Category { get; set; }

    /// <summary>Owner of the task (the user who created it).</summary>
    public Guid CreatedById { get; set; }

    public User? CreatedByUser { get; set; }

    public Guid? AssignedToId { get; set; }

    public User? AssignedTo { get; set; }

    /// <summary>Concurrency token (SQL Server rowversion) to prevent lost updates.</summary>
    public byte[] RowVersion { get; set; } = [];

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid? DeletedBy { get; set; }
}
