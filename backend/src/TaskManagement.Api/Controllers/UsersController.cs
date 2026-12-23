using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskManagement.Api.Extensions;
using TaskManagement.Api.Security;
using TaskManagement.Application.Abstractions;
using TaskManagement.Application.Auth;
using TaskManagement.Application.Common;
using TaskManagement.Application.Users;

namespace TaskManagement.Api.Controllers;

/// <summary>The current user's profile and the admin user management endpoints.</summary>
[ApiController]
[Route("api/v1/users")]
[Produces("application/json")]
public sealed class UsersController(IUserService userService, ICurrentUser currentUser) : ControllerBase
{
    private readonly IUserService _userService = userService ?? throw new ArgumentNullException(nameof(userService));
    private readonly ICurrentUser _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));

    /// <summary>Profile of the logged-in user. The id always comes from the token, never from the request.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<UserProfile>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMe(CancellationToken cancellationToken)
    {
        if (_currentUser.UserId is not { } userId)
        {
            return Unauthorized();
        }

        var profile = await _userService.GetProfileAsync(userId, cancellationToken);

        // A valid token for a deleted account is treated like a missing login.
        return profile is null ? Unauthorized() : Ok(profile);
    }

    /// <summary>Paged user list with optional search (Admin only).</summary>
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [ProducesResponseType<PagedResult<UserSummary>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List(
        [FromQuery] UserListQuery query,
        [FromServices] IValidator<UserListQuery> validator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(validator);

        var validation = await validator.ValidateAsync(query, cancellationToken);
        if (!validation.IsValid)
        {
            return this.ValidationFailed(validation);
        }

        return Ok(await _userService.ListAsync(query, cancellationToken));
    }

    /// <summary>Promote a user to Admin or demote an Admin to User (Admin only).</summary>
    [HttpPatch("{id:guid}/role")]
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ChangeRole(
        Guid id,
        ChangeRoleRequest request,
        [FromServices] IValidator<ChangeRoleRequest> validator,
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

        var outcome = await _userService.ChangeRoleAsync(actorId, id, request.Role!.Value, cancellationToken);
        return outcome switch
        {
            RoleChangeOutcome.Changed or RoleChangeOutcome.Unchanged => NoContent(),
            RoleChangeOutcome.UserNotFound => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "User not found."),
            RoleChangeOutcome.CannotChangeOwnRole => Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "You cannot change your own role."),
            // ActorNotAdmin: the caller lost the Admin role after the request was authorized.
            _ => Forbid(),
        };
    }
}
