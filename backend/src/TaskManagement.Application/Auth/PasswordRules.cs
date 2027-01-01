namespace TaskManagement.Application.Auth;

/// <summary>
/// Password policy based on NIST SP 800-63B: long passwords instead of composition rules,
/// plus a block list of very common passwords and passwords built from the user's own details.
/// </summary>
public static class PasswordRules
{
    public const int MinLength = 12;

    /// <summary>Upper bound keeps hashing cost predictable (protects against very long password DoS).</summary>
    public const int MaxLength = 128;

    public const int MinDistinctCharacters = 4;

    private const int MinPersonalInfoLength = 3;

    private static readonly HashSet<string> CommonPasswords = new(StringComparer.OrdinalIgnoreCase)
    {
        "123456789012", "1234567890123", "12345678901234", "123123123123", "111111111111",
        "000000000000", "password1234", "password12345", "password123456", "passwordpassword",
        "qwertyuiop12", "qwertyuiop123", "qwerty123456", "qwertyqwerty", "1q2w3e4r5t6y",
        "1qaz2wsx3edc", "iloveyou1234", "welcome12345", "letmein12345", "administrator",
        "admin1234567", "adminadmin12", "changeme1234", "abc123456789", "abcdefghijkl",
        "pakistan1234", "pakistan12345", "football1234", "baseball1234", "superman1234",
        "trustno11234", "monkey123456", "dragon123456", "sunshine1234", "princess1234",
    };

    public static bool IsCommon(string password) => CommonPasswords.Contains(password);

    public static bool HasEnoughDistinctCharacters(string password) =>
        password.Distinct().Count() >= MinDistinctCharacters;

    /// <summary>True when the password contains the user name or the local part of the e-mail address.</summary>
    public static bool ContainsPersonalInfo(string password, string? userName, string? email)
    {
        ArgumentNullException.ThrowIfNull(password);

        var emailLocalPart = email?.Split('@')[0];
        return ContainsPart(password, userName) || ContainsPart(password, emailLocalPart);
    }

    private static bool ContainsPart(string password, string? part) =>
        !string.IsNullOrWhiteSpace(part)
        && part.Trim().Length >= MinPersonalInfoLength
        && password.Contains(part.Trim(), StringComparison.OrdinalIgnoreCase);
}
