namespace TaskManagement.Application.Auth;

public interface IAuthService
{
    Task<AuthResult<UserProfile>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);

    Task<AuthResult<AuthSession>> LoginAsync(LoginRequest request, string? clientIp, CancellationToken cancellationToken);

    /// <summary>Rotates the refresh token. Reuse of an already rotated token revokes the whole session family.</summary>
    Task<AuthResult<AuthSession>> RefreshAsync(string refreshToken, string? clientIp, CancellationToken cancellationToken);

    /// <summary>Revokes the session family of the given refresh token. Unknown tokens are ignored.</summary>
    Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken);

    /// <summary>Changes the password and revokes every active session of the user.</summary>
    Task<AuthResult<bool>> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken);

    /// <summary>True when the refresh token exists and belongs to the user (revoked or not).</summary>
    Task<bool> IsRefreshTokenOwnedByAsync(string? refreshToken, Guid userId, CancellationToken cancellationToken);
}
