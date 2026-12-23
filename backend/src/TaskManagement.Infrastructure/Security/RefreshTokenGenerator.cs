using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace TaskManagement.Infrastructure.Security;

/// <summary>Creates unguessable refresh tokens and the hashes stored in the database.</summary>
internal static class RefreshTokenGenerator
{
    /// <summary>512 bits from a cryptographically secure random generator.</summary>
    public const int TokenSizeBytes = 64;

    /// <summary>Upper bound for an incoming token; anything longer cannot be ours and is not hashed.</summary>
    public const int MaxTokenLength = 128;

    public static string CreateToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenSizeBytes));

    /// <summary>
    /// SHA-256 is enough here (unlike for passwords): the token has 512 bits of entropy, so it cannot be brute-forced.
    /// </summary>
    public static string Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
