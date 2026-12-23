using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TaskManagement.Application.Auth;
using TaskManagement.Application.Common;
using TaskManagement.Application.Users;
using TaskManagement.Domain.Entities;
using TaskManagement.Domain.Enums;
using TaskManagement.Infrastructure.Logging;
using TaskManagement.Infrastructure.Persistence;

namespace TaskManagement.Infrastructure.Users;

/// <summary>
/// Profile, admin user list and role changes. All queries are LINQ, so user input always reaches
/// SQL Server as parameters (search text included).
/// </summary>
internal sealed class UserService(
    AppDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<UserService> logger) : IUserService
{
    private const string CaseInsensitiveCollation = "Latin1_General_100_CI_AS";

    private readonly AppDbContext _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    private readonly TimeProvider _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    private readonly ILogger<UserService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private IQueryable<User> ActiveUsers => _dbContext.Users.AsNoTracking().Where(u => !u.IsDeleted);

    public Task<UserProfile?> GetProfileAsync(Guid userId, CancellationToken cancellationToken) =>
        ActiveUsers
            .Where(u => u.Id == userId)
            .Select(u => new UserProfile(u.Id, u.FullName, u.Email, u.UserName, u.Role))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<PagedResult<UserSummary>> ListAsync(UserListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var users = ActiveUsers;
        var search = query.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            // string.Contains becomes LIKE with a parameter; EF Core escapes %, _ and [ so they match literally.
            // FullName has no normalized copy, so the comparison names a case-insensitive collation explicitly and
            // does not depend on the database default (a case-sensitive server would otherwise miss "lovelace").
            var normalized = search.ToUpperInvariant();
            users = users.Where(u =>
                u.NormalizedUserName.Contains(normalized)
                || u.NormalizedEmail.Contains(normalized)
                || EF.Functions.Collate(u.FullName, CaseInsensitiveCollation).Contains(search));
        }

        var totalCount = await users.CountAsync(cancellationToken);
        var items = await users
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(u => new UserSummary(u.Id, u.FullName, u.Email, u.UserName, u.Role, u.CreatedAt))
            .ToListAsync(cancellationToken);

        return new PagedResult<UserSummary>(items, query.Page, query.PageSize, totalCount);
    }

    public async Task<RoleChangeOutcome> ChangeRoleAsync(
        Guid actorUserId,
        Guid targetUserId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown role.");
        }

        if (actorUserId == targetUserId)
        {
            InfrastructureLog.RoleChangeRejected(_logger, actorUserId, targetUserId, RoleChangeOutcome.CannotChangeOwnRole);
            return RoleChangeOutcome.CannotChangeOwnRole;
        }

        // Serializable isolation: when two admins demote each other at the same moment, both cannot see the
        // other as still being an admin. SQL Server picks a deadlock victim, the execution strategy retries it,
        // and the retry sees that its actor is no longer an admin. So at least one admin always remains.
        var strategy = _dbContext.Database.CreateExecutionStrategy();
        var outcome = await strategy.ExecuteAsync(
            (actorUserId, targetUserId, role),
            async (_, state, ct) => await ChangeRoleInTransactionAsync(state.actorUserId, state.targetUserId, state.role, ct),
            verifySucceeded: null,
            cancellationToken);

        if (outcome is not (RoleChangeOutcome.Changed or RoleChangeOutcome.Unchanged))
        {
            InfrastructureLog.RoleChangeRejected(_logger, actorUserId, targetUserId, outcome);
        }

        return outcome;
    }

    public Task<bool> IsActiveAdminAsync(Guid userId, CancellationToken cancellationToken) =>
        ActiveUsers.AnyAsync(u => u.Id == userId && u.Role == UserRole.Admin, cancellationToken);

    private async Task<RoleChangeOutcome> ChangeRoleInTransactionAsync(
        Guid actorUserId,
        Guid targetUserId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        await using var transaction =
            await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        // Checked again inside the transaction: the actor may have been demoted since the request was authorized.
        if (!await IsActiveAdminAsync(actorUserId, cancellationToken))
        {
            return RoleChangeOutcome.ActorNotAdmin;
        }

        var currentRole = await ActiveUsers
            .Where(u => u.Id == targetUserId)
            .Select(u => (UserRole?)u.Role)
            .SingleOrDefaultAsync(cancellationToken);

        if (currentRole is null)
        {
            return RoleChangeOutcome.UserNotFound;
        }

        if (currentRole == role)
        {
            return RoleChangeOutcome.Unchanged;
        }

        // ExecuteUpdate skips the audit interceptor, so the audit fields are set here.
        await _dbContext.Users
            .Where(u => u.Id == targetUserId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(u => u.Role, role)
                    .SetProperty(u => u.UpdatedAt, _timeProvider.GetUtcNow())
                    .SetProperty(u => u.UpdatedBy, actorUserId),
                cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        InfrastructureLog.UserRoleChanged(_logger, actorUserId, targetUserId, currentRole.Value, role);
        return RoleChangeOutcome.Changed;
    }
}
