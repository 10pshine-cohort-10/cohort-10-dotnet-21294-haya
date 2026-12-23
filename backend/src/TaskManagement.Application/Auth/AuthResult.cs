namespace TaskManagement.Application.Auth;

public enum AuthError
{
    None = 0,

    /// <summary>Wrong login or password, unknown account or locked-out account (deliberately indistinguishable).</summary>
    InvalidCredentials,

    /// <summary>Missing, unknown, expired, revoked or reused refresh token.</summary>
    InvalidRefreshToken,

    /// <summary>The e-mail address or user name is already registered.</summary>
    DuplicateUser,

    IncorrectCurrentPassword,

    /// <summary>The new password contains the user's own user name or e-mail.</summary>
    PasswordContainsPersonalInfo,

    UserNotFound,
}

/// <summary>Outcome of an authentication operation: either a value or an expected, non-exceptional error.</summary>
public sealed class AuthResult<T>
{
    internal AuthResult(T? value, AuthError error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }

    public AuthError Error { get; }

    public bool Succeeded => Error == AuthError.None;
}

public static class AuthResult
{
    public static AuthResult<T> Success<T>(T value) => new(value, AuthError.None);

    public static AuthResult<T> Failure<T>(AuthError error) =>
        error == AuthError.None
            ? throw new ArgumentException("A failure needs an error.", nameof(error))
            : new AuthResult<T>(default, error);
}
