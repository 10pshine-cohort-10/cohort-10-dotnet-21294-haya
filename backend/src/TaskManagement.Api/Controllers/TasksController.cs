using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskManagement.Api.Extensions;
using TaskManagement.Application.Abstractions;
using TaskManagement.Application.Common;
using TaskManagement.Application.Tasks;

namespace TaskManagement.Api.Controllers;

/// <summary>
/// Tasks. Every endpoint needs a logged-in user; the service checks per task what the caller may see and change
/// (admin, owner or assignee), so ids in the URL cannot be used to reach other people's tasks.
/// </summary>
[ApiController]
[Route("api/v1/tasks")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class TasksController(ITaskService taskService, ICurrentUser currentUser) : ControllerBase
{
    private readonly ITaskService _taskService = taskService ?? throw new ArgumentNullException(nameof(taskService));
    private readonly ICurrentUser _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));

    /// <summary>Search, filter, sort and page the tasks the caller may see.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<TaskDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List(
        [FromQuery] TaskListQuery query,
        [FromServices] IValidator<TaskListQuery> validator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(validator);

        if (_currentUser.UserId is not { } actorId)
        {
            return Unauthorized();
        }

        var validation = await validator.ValidateAsync(query, cancellationToken);
        if (!validation.IsValid)
        {
            return this.ValidationFailed(validation);
        }

        return ToResponse(await _taskService.ListAsync(actorId, query, cancellationToken), Ok);
    }

    /// <summary>Completed / in progress / pending counts for the dashboard.</summary>
    [HttpGet("stats")]
    [ProducesResponseType<TaskStats>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Stats(CancellationToken cancellationToken)
    {
        if (_currentUser.UserId is not { } actorId)
        {
            return Unauthorized();
        }

        return ToResponse(await _taskService.GetStatsAsync(actorId, cancellationToken), Ok);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        if (_currentUser.UserId is not { } actorId)
        {
            return Unauthorized();
        }

        return ToResponse(await _taskService.GetAsync(actorId, id, cancellationToken), Ok);
    }

    [HttpPost]
    [ProducesResponseType<TaskDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Create(
        CreateTaskRequest request,
        [FromServices] IValidator<CreateTaskRequest> validator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(validator);

        if (_currentUser.UserId is not { } actorId)
        {
            return Unauthorized();
        }

        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return this.ValidationFailed(validation);
        }

        return ToResponse(
            await _taskService.CreateAsync(actorId, request, cancellationToken),
            task => CreatedAtAction(nameof(Get), new { id = task.Id }, task));
    }

    /// <summary>Replaces the task's fields (owner or admin). Send the task's rowVersion.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        Guid id,
        UpdateTaskRequest request,
        [FromServices] IValidator<UpdateTaskRequest> validator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(validator);

        if (_currentUser.UserId is not { } actorId)
        {
            return Unauthorized();
        }

        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return this.ValidationFailed(validation);
        }

        return ToResponse(await _taskService.UpdateAsync(actorId, id, request, cancellationToken), Ok);
    }

    /// <summary>Changes only the status (admin, owner or assignee). Send the task's rowVersion.</summary>
    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateStatus(
        Guid id,
        UpdateTaskStatusRequest request,
        [FromServices] IValidator<UpdateTaskStatusRequest> validator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(validator);

        if (_currentUser.UserId is not { } actorId)
        {
            return Unauthorized();
        }

        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return this.ValidationFailed(validation);
        }

        return ToResponse(await _taskService.UpdateStatusAsync(actorId, id, request, cancellationToken), Ok);
    }

    /// <summary>Soft delete (owner or admin). The row stays in the database with IsDeleted = true.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        if (_currentUser.UserId is not { } actorId)
        {
            return Unauthorized();
        }

        return ToResponse(await _taskService.DeleteAsync(actorId, id, cancellationToken), _ => NoContent());
    }

    private IActionResult ToResponse<T>(OperationResult<T> result, Func<T, IActionResult> onSuccess) =>
        result.Succeeded ? onSuccess(result.Value!) : this.OperationFailed(result.Error);
}
