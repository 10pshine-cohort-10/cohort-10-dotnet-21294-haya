using TaskManagement.Application.Common;
using TaskManagement.Domain.Enums;

namespace TaskManagement.Application.Tasks;

public sealed record UserReference(Guid Id, string FullName);

public sealed record CategoryReference(Guid Id, string Name);

/// <summary>
/// A task as returned by the API. <see cref="RowVersion"/> must be sent back on update, so a change made by
/// someone else in the meantime is detected instead of being overwritten.
/// </summary>
public sealed record TaskDto(
    Guid Id,
    string Title,
    string? Description,
    TaskItemStatus Status,
    TaskPriority Priority,
    DateTimeOffset? DueDate,
    CategoryReference? Category,
    UserReference CreatedBy,
    UserReference? AssignedTo,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    string RowVersion);

/// <summary>Body of POST /tasks. Status and priority default to Pending and Medium.</summary>
public sealed record CreateTaskRequest(
    string Title,
    string? Description,
    TaskItemStatus? Status,
    TaskPriority? Priority,
    Guid? CategoryId,
    DateTimeOffset? DueDate,
    Guid? AssignedToId);

/// <summary>Body of PUT /tasks/{id}: replaces every editable field.</summary>
public sealed record UpdateTaskRequest(
    string Title,
    string? Description,
    TaskItemStatus? Status,
    TaskPriority? Priority,
    Guid? CategoryId,
    DateTimeOffset? DueDate,
    Guid? AssignedToId,
    string RowVersion);

/// <summary>Body of PATCH /tasks/{id}/status. Also allowed for the user the task is assigned to.</summary>
public sealed record UpdateTaskStatusRequest(TaskItemStatus? Status, string RowVersion);

/// <summary>Counts for the dashboard. Users get the tasks they created or were assigned; admins get all tasks.</summary>
public sealed record TaskStats(int Pending, int InProgress, int Completed)
{
    public int Total => Pending + InProgress + Completed;
}

/// <summary>Query string of GET /tasks. Everything runs in the database.</summary>
public sealed class TaskListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxSearchLength = 100;
    public const string DefaultSortBy = TaskSortFields.CreatedAt;
    public const string Ascending = "asc";
    public const string Descending = "desc";

    /// <summary>Matches part of the title or description.</summary>
    public string? Search { get; init; }

    public TaskItemStatus? Status { get; init; }

    public TaskPriority? Priority { get; init; }

    public Guid? CategoryId { get; init; }

    public Guid? AssignedToId { get; init; }

    public DateTimeOffset? DueFrom { get; init; }

    public DateTimeOffset? DueTo { get; init; }

    /// <summary>One of <see cref="TaskSortFields.All"/> (case-insensitive).</summary>
    public string? SortBy { get; init; }

    /// <summary>"asc" or "desc".</summary>
    public string? SortDir { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = DefaultPageSize;
}

/// <summary>The only fields the task list can be sorted by. User input is matched against this list, never used as SQL.</summary>
public static class TaskSortFields
{
    public const string Title = "title";
    public const string DueDate = "dueDate";
    public const string Priority = "priority";
    public const string Status = "status";
    public const string CreatedAt = "createdAt";
    public const string UpdatedAt = "updatedAt";

    public static readonly IReadOnlyList<string> All = [Title, DueDate, Priority, Status, CreatedAt, UpdatedAt];

    public static bool IsKnown(string? value) =>
        value is null || All.Contains(value, StringComparer.OrdinalIgnoreCase);
}

public interface ITaskService
{
    Task<OperationResult<PagedResult<TaskDto>>> ListAsync(Guid actorId, TaskListQuery query, CancellationToken cancellationToken);

    Task<OperationResult<TaskDto>> GetAsync(Guid actorId, Guid taskId, CancellationToken cancellationToken);

    Task<OperationResult<TaskDto>> CreateAsync(Guid actorId, CreateTaskRequest request, CancellationToken cancellationToken);

    Task<OperationResult<TaskDto>> UpdateAsync(
        Guid actorId, Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken);

    Task<OperationResult<TaskDto>> UpdateStatusAsync(
        Guid actorId, Guid taskId, UpdateTaskStatusRequest request, CancellationToken cancellationToken);

    /// <summary>Soft delete (owner or admin).</summary>
    Task<OperationResult<bool>> DeleteAsync(Guid actorId, Guid taskId, CancellationToken cancellationToken);

    Task<OperationResult<TaskStats>> GetStatsAsync(Guid actorId, CancellationToken cancellationToken);
}
