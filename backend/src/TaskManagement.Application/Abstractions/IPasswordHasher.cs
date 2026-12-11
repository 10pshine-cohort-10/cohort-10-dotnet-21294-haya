namespace TaskManagement.Application.Abstractions;

/// <summary>Hashes and verifies passwords with a slow, salted algorithm (PBKDF2).</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    PasswordCheckResult Verify(string passwordHash, string providedPassword);
}

public enum PasswordCheckResult
{
    Failed = 0,
    Success = 1,

    /// <summary>The password is correct but the hash uses old parameters and should be re-hashed.</summary>
    SuccessRehashNeeded = 2,
}
