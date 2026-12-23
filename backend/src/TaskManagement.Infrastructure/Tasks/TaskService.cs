using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using TaskManagement.Application.Common;
using TaskManagement.Application.Tasks;
using TaskManagement.Domain.Entities;
using TaskManagement.Domain.Enums;
using TaskManagement.Infrastructure.Logging;
using TaskManagement.Infrastructure.Persistence;

namespace TaskManagement.Infrastructure.Tasks;

/// <summary>
/// Task use cases with object-level authorization on every call:
/// <list type="bullet">
/// <item>Admins see and change every task and can assign tasks to anyone.</item>
/// <item>Users see the tasks they created or were assigned. They fully edit and delete their own tasks, only
/// change the status of tasks assigned to them, and cannot assign tasks to other people.</item>
/// <item>A task the caller may not see gives <see cref="OperationError.NotFound"/>, so its existence is not revealed.</item>
/// </list>
/// The caller's role is read from the database on each request, never trusted from the token alone.
/// </summary>
internal sealed class TaskService(AppDbContext dbContext, ILogger<TaskService> logger) : ITaskService
{
    private static readonly Expression<Func<TaskItem, TaskDto>> ToDto = t => new TaskDto(
        t.Id,
        t.Title,
        t.Description,
        t.Status,
        t.Priority,
        t.DueDate,
        t.Category == null ? null : new CategoryReference(t.Category.Id, t.Category.Name),
        new UserReference(t.CreatedByUser!.Id, t.CreatedByUser.FullName),
        t.AssignedTo == null ? null : new UserReference(t.AssignedTo.Id, t.AssignedTo.FullName),
        t.CreatedAt,
        t.UpdatedAt,
        Convert.ToBase64String(t.RowVersion));

    // Enums are stored as text, so text order would be wrong ("High" < "Low" < "Medium"). Sort by rank instead.
    private static readonly Expression<Func<TaskItem, int>> PriorityRank =
        t => t.Priority == TaskPriority.High ? 3 : t.Priority == TaskPriority.Medium ? 2 : 1;

    private static readonly Expression<Func<TaskItem, int>> StatusRank =
        t => t.Status == TaskItemStatus.Completed ? 3 : t.Status == TaskItemStatus.InProgress ? 2 : 1;

    private readonly AppDbContext _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    private readonly ILogger<TaskService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<OperationResult<PagedResult<TaskDto>>> ListAsync(
        Guid actorId, TaskListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await FindActorAsync(actorId, cancellationToken) is not { } actor)
        {
            return OperationResult.Failure<PagedResult<TaskDto>>(OperationError.Forbidden);
        }

        var tasks = ApplyFilters(VisibleTasks(actor), query);
        var totalCount = await tasks.CountAsync(cancellationToken);
        var items = await ApplySort(tasks, query)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(ToDto)
            .ToListAsync(cancellationToken);

        return OperationResult.Success(new PagedResult<TaskDto>(items, query.Page, query.PageSize, totalCount));
    }

    public async Task<OperationResult<TaskDto>> GetAsync(Guid actorId, Guid taskId, CancellationToken cancellationToken)
    {
        if (await FindActorAsync(actorId, cancellationToken) is not { } actor)
        {
            return OperationResult.Failure<TaskDto>(OperationError.Forbidden);
        }

        var task = await VisibleTasks(actor).Where(t => t.Id == taskId).Select(ToDto).SingleOrDefaultAsync(cancellationToken);
        return task is null
            ? OperationResult.Failure<TaskDto>(OperationError.NotFound)
            : OperationResult.Success(task);
    }

    public async Task<OperationResult<TaskDto>> CreateAsync(
        Guid actorId, CreateTaskRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var taskId = Guid.NewGuid();
        var result = await InActorTransactionAsync(
            actorId,
            (actor, ct) => CreateCoreAsync(actor, taskId, request, ct),
            async ct => await _dbContext.Tasks.AsNoTracking().AnyAsync(t => t.Id == taskId, ct),
            cancellationToken);

        return result.Succeeded
            ? await GetAsync(actorId, taskId, cancellationToken)
            : OperationResult.Failure<TaskDto>(result.Error);
    }

    public async Task<OperationResult<TaskDto>> UpdateAsync(
        Guid actorId, Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = await InActorTransactionAsync(
            actorId, (actor, ct) => UpdateCoreAsync(actor, taskId, request, ct), wasCommitted: null, cancellationToken);

        // The edit is committed at this point. Reading it back uses the caller's role at this moment, so an
        // admin demoted in the meantime gets 404 for a task they no longer may see, as for any other read.
        return result.Succeeded
            ? await GetAsync(actorId, taskId, cancellationToken)
            : OperationResult.Failure<TaskDto>(result.Error);
    }

    public async Task<OperationResult<TaskDto>> UpdateStatusAsync(
        Guid actorId, Guid taskId, UpdateTaskStatusRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = await InActorTransactionAsync(
            actorId, (actor, ct) => UpdateStatusCoreAsync(actor, taskId, request, ct), wasCommitted: null, cancellationToken);

        return result.Succeeded
            ? await GetAsync(actorId, taskId, cancellationToken)
            : OperationResult.Failure<TaskDto>(result.Error);
    }

    public Task<OperationResult<bool>> DeleteAsync(Guid actorId, Guid taskId, CancellationToken cancellationToken) =>
        InActorTransactionAsync(
            actorId,
            (actor, ct) => DeleteCoreAsync(actor, taskId, ct),
            async ct => await _dbContext.Tasks.IgnoreQueryFilters().AsNoTracking().AnyAsync(t => t.Id == taskId && t.IsDeleted, ct),
            cancellationToken);

    private async Task<OperationResult<bool>> CreateCoreAsync(
        Actor actor, Guid taskId, CreateTaskRequest request, CancellationToken cancellationToken)
    {
        // Only admins assign tasks to other people.
        if (!actor.IsAdmin && request.AssignedToId is { } assignee && assignee != actor.Id)
        {
            return OperationResult.Failure<bool>(OperationError.Forbidden);
        }

        var referenceError = await ValidateReferencesAsync(request.CategoryId, request.AssignedToId, cancellationToken);
        if (referenceError != OperationError.None)
        {
            return OperationResult.Failure<bool>(referenceError);
        }

        var task = new TaskItem
        {
            Id = taskId,
            Title = request.Title.Trim(),
            Description = NormalizeDescription(request.Description),
            Status = request.Status ?? TaskItemStatus.Pending,
            Priority = request.Priority ?? TaskPriority.Medium,
            DueDate = request.DueDate,
            CategoryId = request.CategoryId,
            CreatedById = actor.Id,
            AssignedToId = request.AssignedToId,
        };
        _dbContext.Tasks.Add(task);
        await _dbContext.SaveChangesAsync(cancellationToken);

        InfrastructureLog.TaskCreated(_logger, task.Id, actor.Id);
        return OperationResult.Success(true);
    }

    private async Task<OperationResult<bool>> UpdateCoreAsync(
        Actor actor, Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken)
    {
        var (task, error) = await LoadForChangeAsync(actor, taskId, cancellationToken);
        if (error != OperationError.None)
        {
            return OperationResult.Failure<bool>(error);
        }

        // Full edit: owner or admin. An assignee may only change the status (UpdateStatusAsync).
        // Only admins may change who the task is assigned to.
        if (!actor.IsAdmin && (task!.CreatedById != actor.Id || request.AssignedToId != task.AssignedToId))
        {
            return OperationResult.Failure<bool>(OperationError.Forbidden);
        }

        var referenceError = await ValidateReferencesAsync(
            request.CategoryId != task!.CategoryId ? request.CategoryId : null,
            request.AssignedToId != task.AssignedToId ? request.AssignedToId : null,
            cancellationToken);
        if (referenceError != OperationError.None)
        {
            return OperationResult.Failure<bool>(referenceError);
        }

        if (!UseClientRowVersion(task, request.RowVersion))
        {
            return OperationResult.Failure<bool>(OperationError.ConcurrencyConflict);
        }

        task.Title = request.Title.Trim();
        task.Description = NormalizeDescription(request.Description);
        task.Status = request.Status!.Value;
        task.Priority = request.Priority!.Value;
        task.CategoryId = request.CategoryId;
        task.DueDate = request.DueDate;
        task.AssignedToId = request.AssignedToId;

        if (!await TrySaveAsync(task, cancellationToken))
        {
            return OperationResult.Failure<bool>(OperationError.ConcurrencyConflict);
        }

        InfrastructureLog.TaskUpdated(_logger, task.Id, actor.Id);
        return OperationResult.Success(true);
    }

    private async Task<OperationResult<bool>> UpdateStatusCoreAsync(
        Actor actor, Guid taskId, UpdateTaskStatusRequest request, CancellationToken cancellationToken)
    {
        // Anyone who can see the task (admin, owner or assignee) may change its status.
        var (task, error) = await LoadForChangeAsync(actor, taskId, cancellationToken);
        if (error != OperationError.None)
        {
            return OperationResult.Failure<bool>(error);
        }

        if (!UseClientRowVersion(task!, request.RowVersion))
        {
            return OperationResult.Failure<bool>(OperationError.ConcurrencyConflict);
        }

        var oldStatus = task!.Status;
        task.Status = request.Status!.Value;
        if (!await TrySaveAsync(task, cancellationToken))
        {
            return OperationResult.Failure<bool>(OperationError.ConcurrencyConflict);
        }

        InfrastructureLog.TaskStatusChanged(_logger, task.Id, actor.Id, oldStatus, task.Status);
        return OperationResult.Success(true);
    }

    private async Task<OperationResult<bool>> DeleteCoreAsync(Actor actor, Guid taskId, CancellationToken cancellationToken)
    {
        var (task, error) = await LoadForChangeAsync(actor, taskId, cancellationToken);
        if (error != OperationError.None)
        {
            return OperationResult.Failure<bool>(error);
        }

        if (!actor.IsAdmin && task!.CreatedById != actor.Id)
        {
            return OperationResult.Failure<bool>(OperationError.Forbidden);
        }

        // The audit interceptor turns this into a soft delete (IsDeleted, DeletedAt, DeletedBy). The row version
        // loaded above is checked by the UPDATE, so a change made in between gives 409 instead of being hidden.
        _dbContext.Tasks.Remove(task!);
        if (!await TrySaveAsync(task!, cancellationToken))
        {
            return OperationResult.Failure<bool>(OperationError.ConcurrencyConflict);
        }

        InfrastructureLog.TaskDeleted(_logger, task!.Id, actor.Id);
        return OperationResult.Success(true);
    }

    public async Task<OperationResult<TaskStats>> GetStatsAsync(Guid actorId, CancellationToken cancellationToken)
    {
        if (await FindActorAsync(actorId, cancellationToken) is not { } actor)
        {
            return OperationResult.Failure<TaskStats>(OperationError.Forbidden);
        }

        // One GROUP BY query in the database.
        var counts = await VisibleTasks(actor)
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, cancellationToken);

        return OperationResult.Success(new TaskStats(
            counts.GetValueOrDefault(TaskItemStatus.Pending),
            counts.GetValueOrDefault(TaskItemStatus.InProgress),
            counts.GetValueOrDefault(TaskItemStatus.Completed)));
    }

    private static IQueryable<TaskItem> ApplyFilters(IQueryable<TaskItem> tasks, TaskListQuery query)
    {
        var search = query.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            // string.Contains becomes LIKE with a parameter; EF Core escapes %, _ and [ so they match literally.
            tasks = tasks.Where(t => t.Title.Contains(search) || (t.Description != null && t.Description.Contains(search)));
        }

        if (query.Status is { } status)
        {
            tasks = tasks.Where(t => t.Status == status);
        }

        if (query.Priority is { } priority)
        {
            tasks = tasks.Where(t => t.Priority == priority);
        }

        if (query.CategoryId is { } categoryId)
        {
            tasks = tasks.Where(t => t.CategoryId == categoryId);
        }

        if (query.AssignedToId is { } assignedToId)
        {
            tasks = tasks.Where(t => t.AssignedToId == assignedToId);
        }

        if (query.DueFrom is { } dueFrom)
        {
            tasks = tasks.Where(t => t.DueDate >= dueFrom);
        }

        if (query.DueTo is { } dueTo)
        {
            tasks = tasks.Where(t => t.DueDate <= dueTo);
        }

        return tasks;
    }

    /// <summary>Maps the whitelisted sort field to a fixed expression; the user's text never reaches SQL.</summary>
    private static IOrderedQueryable<TaskItem> ApplySort(IQueryable<TaskItem> tasks, TaskListQuery query)
    {
        // Default: newest first. With an explicit field the default direction is ascending.
        var descending = query.SortDir is null
            ? query.SortBy is null
            : query.SortDir.Equals(TaskListQuery.Descending, StringComparison.OrdinalIgnoreCase);
        var field = query.SortBy ?? TaskListQuery.DefaultSortBy;

        var ordered = field.ToUpperInvariant() switch
        {
            "TITLE" => Order(tasks, t => t.Title, descending),
            // Tasks without a due date always come last.
            "DUEDATE" => Then(tasks.OrderBy(t => t.DueDate == null ? 1 : 0), t => t.DueDate, descending),
            "PRIORITY" => Order(tasks, PriorityRank, descending),
            "STATUS" => Order(tasks, StatusRank, descending),
            "UPDATEDAT" => Order(tasks, t => t.UpdatedAt ?? t.CreatedAt, descending),
            _ => Order(tasks, t => t.CreatedAt, descending),
        };

        // A unique tie-breaker keeps paging stable.
        return ordered.ThenBy(t => t.Id);
    }

    private static IOrderedQueryable<TaskItem> Order<TKey>(
        IQueryable<TaskItem> tasks, Expression<Func<TaskItem, TKey>> key, bool descending) =>
        descending ? tasks.OrderByDescending(key) : tasks.OrderBy(key);

    private static IOrderedQueryable<TaskItem> Then<TKey>(
        IOrderedQueryable<TaskItem> tasks, Expression<Func<TaskItem, TKey>> key, bool descending) =>
        descending ? tasks.ThenByDescending(key) : tasks.ThenBy(key);

    private static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    private static bool CanSee(Actor actor, TaskItem task) =>
        actor.IsAdmin || task.CreatedById == actor.Id || task.AssignedToId == actor.Id;

    /// <summary>
    /// Rejects a stale row version at once, and also makes SQL Server check it in the UPDATE, so a change made
    /// between this read and the save is detected too.
    /// </summary>
    private bool UseClientRowVersion(TaskItem task, string rowVersion)
    {
        var expected = Convert.FromBase64String(rowVersion);
        if (!expected.AsSpan().SequenceEqual(task.RowVersion))
        {
            return false;
        }

        _dbContext.Entry(task).Property(t => t.RowVersion).OriginalValue = expected;
        return true;
    }

    private async Task<bool> TrySaveAsync(TaskItem task, CancellationToken cancellationToken)
    {
        var entry = _dbContext.Entry(task);
        if (entry.State == EntityState.Unchanged)
        {
            // Nothing changed, so EF Core would send no UPDATE and could not notice a competing change made after
            // the row was loaded. Marking one column forces "UPDATE ... WHERE RowVersion = @expected"; the cost
            // is that UpdatedAt/UpdatedBy are stamped for a save that changed nothing.
            entry.Property(t => t.Title).IsModified = true;
        }

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            InfrastructureLog.TaskConcurrencyConflict(_logger, task.Id);
            _dbContext.ChangeTracker.Clear();
            return false;
        }
    }

    private IQueryable<TaskItem> VisibleTasks(Actor actor)
    {
        // The global query filter already hides soft-deleted tasks.
        var tasks = _dbContext.Tasks.AsNoTracking();
        return actor.IsAdmin
            ? tasks
            : tasks.Where(t => t.CreatedById == actor.Id || t.AssignedToId == actor.Id);
    }

    private Task<Actor?> FindActorAsync(Guid userId, CancellationToken cancellationToken) =>
        _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId && !u.IsDeleted)
            .Select(u => new Actor(u.Id, u.Role == UserRole.Admin))
            .SingleOrDefaultAsync(cancellationToken)!;

    private async Task<(TaskItem? Task, OperationError Error)> LoadForChangeAsync(
        Actor actor, Guid taskId, CancellationToken cancellationToken)
    {
        var task = await _dbContext.Tasks.SingleOrDefaultAsync(t => t.Id == taskId, cancellationToken);
        return task is null || !CanSee(actor, task)
            ? (null, OperationError.NotFound)
            : (task, OperationError.None);
    }

    /// <summary>
    /// Runs a change in one transaction that starts by locking the caller's user row and then reads the caller's
    /// role. A role change for the same user waits for this transaction (or has already committed and is seen),
    /// so an admin who is being demoted cannot finish an admin-only change after the demotion.
    /// The transaction commits only when the work succeeds.
    /// </summary>
    /// <param name="wasCommitted">
    /// Checked when a transient error happens while committing (the commit may have succeeded without the
    /// acknowledgement arriving). Null means the work is simply run again, which then fails safely with 409.
    /// </param>
    private Task<OperationResult<bool>> InActorTransactionAsync(
        Guid actorId,
        Func<Actor, CancellationToken, Task<OperationResult<bool>>> work,
        Func<CancellationToken, Task<bool>>? wasCommitted,
        CancellationToken cancellationToken)
    {
        var strategy = _dbContext.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(
            actorId,
            async (context, id, ct) =>
            {
                context.ChangeTracker.Clear();
                await using var transaction = await context.Database.BeginTransactionAsync(ct);

                var locked = await _dbContext.Users
                    .Where(u => u.Id == id && !u.IsDeleted)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.Role, u => u.Role), ct);
                if (locked == 0 || await FindActorAsync(id, ct) is not { } actor)
                {
                    return OperationResult.Failure<bool>(OperationError.Forbidden);
                }

                var result = await work(actor, ct);
                if (result.Succeeded)
                {
                    await transaction.CommitAsync(ct);
                }

                return result;
            },
            async (context, _, ct) =>
            {
                context.ChangeTracker.Clear();
                return wasCommitted is not null && await wasCommitted(ct)
                    ? new ExecutionResult<OperationResult<bool>>(successful: true, OperationResult.Success(true))
                    : new ExecutionResult<OperationResult<bool>>(successful: false, OperationResult.Success(false));
            },
            cancellationToken);
    }

    /// <summary>
    /// Checks that a chosen category and assignee exist and are not deleted (null means "not changed").
    /// The category row stays locked until the transaction ends, so it cannot be deleted while a task starts
    /// using it (category deletion takes the same lock before checking for tasks).
    /// </summary>
    private async Task<OperationError> ValidateReferencesAsync(
        Guid? categoryId, Guid? assignedToId, CancellationToken cancellationToken)
    {
        if (categoryId is { } category
            && await _dbContext.Categories
                .Where(c => c.Id == category)
                .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.Name, c => c.Name), cancellationToken) == 0)
        {
            return OperationError.InvalidCategory;
        }

        if (assignedToId is { } assignee
            && !await _dbContext.Users.AnyAsync(u => u.Id == assignee && !u.IsDeleted, cancellationToken))
        {
            return OperationError.InvalidAssignee;
        }

        return OperationError.None;
    }

    private sealed record Actor(Guid Id, bool IsAdmin);
}
