using TaskManagement.Application.Auth;
using TaskManagement.Application.Common;
using TaskManagement.Domain.Enums;

namespace TaskManagement.Application.Users;

public interface IUserService
{
    /// <summary>The profile of an active (not deleted) user, or null.</summary>
    Task<UserProfile?> GetProfileAsync(Guid userId, CancellationToken cancellationToken);

    Task<PagedResult<UserSummary>> ListAsync(UserListQuery query, CancellationToken cancellationToken);

    /// <summary>
    /// Changes the role of <paramref name="targetUserId"/>. Admins cannot change their own role, and the
    /// actor must still be an admin when the change is written. Together these keep at least one admin:
    /// the actor.
    /// </summary>
    Task<RoleChangeOutcome> ChangeRoleAsync(
        Guid actorUserId,
        Guid targetUserId,
        UserRole role,
        CancellationToken cancellationToken);

    /// <summary>True when the user exists, is not deleted and currently has the Admin role in the database.</summary>
    Task<bool> IsActiveAdminAsync(Guid userId, CancellationToken cancellationToken);
}
