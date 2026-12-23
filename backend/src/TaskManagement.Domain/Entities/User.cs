using TaskManagement.Domain.Common;
using TaskManagement.Domain.Enums;

namespace TaskManagement.Domain.Entities;

public class User : AuditableEntity, ISoftDeletable
{
    public const int FullNameMaxLength = 100;
    public const int EmailMaxLength = 256;
    public const int UserNameMaxLength = 50;
    public const int UserNameMinLength = 3;

    /// <summary>Letters, digits, '.', '_' and '-' only. No '@', so a user name can never look like an e-mail address.</summary>
    public const string UserNamePattern = @"\A[A-Za-z0-9._-]+\z";

    public required string FullName { get; set; }

    public required string Email { get; set; }

    /// <summary>Upper-case copy of <see cref="Email"/> used for case-insensitive unique lookups.</summary>
    public required string NormalizedEmail { get; set; }

    public required string UserName { get; set; }

    public required string NormalizedUserName { get; set; }

    /// <summary>Password hash (PBKDF2). The plain password is never stored.</summary>
    public required string PasswordHash { get; set; }

    public UserRole Role { get; set; } = UserRole.User;

    public int AccessFailedCount { get; set; }

    public DateTimeOffset? LockoutEnd { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public Guid? DeletedBy { get; set; }

    public ICollection<RefreshToken> RefreshTokens { get; } = [];

    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Trim().ToUpperInvariant();
    }
}
