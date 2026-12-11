namespace TaskManagement.Domain.Entities;

/// <summary>
/// A refresh token session. Only a hash of the token is stored, so a database leak does not expose usable tokens.
/// Tokens of one login share a <see cref="FamilyId"/>; reuse of a rotated token revokes the whole family.
/// </summary>
public class RefreshToken
{
    public const int TokenHashMaxLength = 128;
    public const int IpAddressMaxLength = 45;
    public const int RevokedReasonMaxLength = 100;

    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public User? User { get; set; }

    public required string TokenHash { get; set; }

    public Guid FamilyId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public string? CreatedByIp { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public string? RevokedReason { get; set; }

    public Guid? ReplacedByTokenId { get; set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;
}
