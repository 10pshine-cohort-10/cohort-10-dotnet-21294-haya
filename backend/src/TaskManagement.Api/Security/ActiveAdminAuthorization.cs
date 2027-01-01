using Microsoft.AspNetCore.Authorization;
using TaskManagement.Application.Users;
using TaskManagement.Domain.Enums;

namespace TaskManagement.Api.Security;

public static class AuthorizationPolicies
{
    /// <summary>The access token must say Admin AND the database must still say Admin.</summary>
    public const string AdminOnly = "AdminOnly";

    public static AuthorizationPolicy CreateAdminOnlyPolicy() =>
        new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireRole(nameof(UserRole.Admin))
            .AddRequirements(new ActiveAdminRequirement())
            .Build();
}

/// <summary>
/// The role claim in an access token stays valid for up to 15 minutes. This requirement checks the
/// database on every admin request, so a demoted or deleted admin loses access immediately.
/// </summary>
public sealed class ActiveAdminRequirement : IAuthorizationRequirement;

internal sealed class ActiveAdminHandler(IUserService userService) : AuthorizationHandler<ActiveAdminRequirement>
{
    private readonly IUserService _userService = userService ?? throw new ArgumentNullException(nameof(userService));

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        ActiveAdminRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);

        if (!Guid.TryParse(context.User.FindFirst(AuthClaims.Subject)?.Value, out var userId))
        {
            return;
        }

        var cancellationToken = (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;
        if (await _userService.IsActiveAdminAsync(userId, cancellationToken))
        {
            context.Succeed(requirement);
        }
    }
}
