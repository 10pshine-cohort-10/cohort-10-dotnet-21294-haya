using TaskManagement.Domain.Enums;

namespace TaskManagement.Application.Users;

/// <summary>Query string for the admin user list. Search and paging run in the database.</summary>
public sealed class UserListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
    public const int MaxPage = 10_000;
    public const int MaxSearchLength = 100;

    /// <summary>Matches part of the full name, user name or e-mail (case-insensitive).</summary>
    public string? Search { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = DefaultPageSize;
}

/// <summary>One row of the admin user list.</summary>
public sealed record UserSummary(
    Guid Id,
    string FullName,
    string Email,
    string UserName,
    UserRole Role,
    DateTimeOffset CreatedAt);

/// <summary>One page of results plus the numbers a client needs to show paging controls.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

/// <summary>Body of PATCH /users/{id}/role. Nullable so a missing value gives a clear validation error.</summary>
public sealed record ChangeRoleRequest(UserRole? Role);

public enum RoleChangeOutcome
{
    Changed,
    Unchanged,
    UserNotFound,
    CannotChangeOwnRole,
    ActorNotAdmin,
}
