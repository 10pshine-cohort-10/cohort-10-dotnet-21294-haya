using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskManagement.Application.Abstractions;
using TaskManagement.Application.Auth;
using TaskManagement.Domain.Entities;
using TaskManagement.Domain.Enums;
using TaskManagement.Infrastructure.Logging;
using TaskManagement.Infrastructure.Options;
using TaskManagement.Infrastructure.Persistence;

namespace TaskManagement.Infrastructure.Security;

/// <summary>
/// Registration, login, refresh-token rotation, logout and password change.
/// All queries are LINQ (parameterized SQL); security counters are updated with single atomic statements.
/// </summary>
internal sealed class AuthService(
    AppDbContext dbContext,
    IPasswordHasher passwordHasher,
    IAccessTokenIssuer accessTokenIssuer,
    IOptions<AuthSettings> authSettings,
    TimeProvider timeProvider,
    ILogger<AuthService> logger) : IAuthService
{
    private const string UnknownIp = "unknown";

    // Hash of a random value: verifying against it costs the same time as a real check, so
    // response times do not reveal whether an account exists.
    private static readonly Lazy<string> DummyPasswordHash =
        new(() => new PasswordHasherAdapter().Hash(RefreshTokenGenerator.CreateToken()));

    private readonly AppDbContext _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    private readonly IPasswordHasher _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
    private readonly IAccessTokenIssuer _accessTokenIssuer =
        accessTokenIssuer ?? throw new ArgumentNullException(nameof(accessTokenIssuer));
    private readonly AuthSettings _settings = (authSettings ?? throw new ArgumentNullException(nameof(authSettings))).Value;
    private readonly TimeProvider _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    private readonly ILogger<AuthService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<AuthResult<UserProfile>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var email = request.Email.Trim();
        var userName = request.UserName.Trim();
        var normalizedEmail = User.Normalize(email);
        var normalizedUserName = User.Normalize(userName);

        // Includes soft-deleted accounts on purpose: their e-mail and user name can never be taken over.
        var exists = await _dbContext.Users.AnyAsync(
            u => u.NormalizedEmail == normalizedEmail || u.NormalizedUserName == normalizedUserName,
            cancellationToken);
        if (exists)
        {
            return AuthResult.Failure<UserProfile>(AuthError.DuplicateUser);
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = request.FullName.Trim(),
            Email = email,
            NormalizedEmail = normalizedEmail,
            UserName = userName,
            NormalizedUserName = normalizedUserName,
            PasswordHash = _passwordHasher.Hash(request.Password),
            Role = UserRole.User,
        };
        _dbContext.Users.Add(user);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // Another request registered the same e-mail or user name between the check and the insert.
            _dbContext.Entry(user).State = EntityState.Detached;
            return AuthResult.Failure<UserProfile>(AuthError.DuplicateUser);
        }

        InfrastructureLog.UserRegistered(_logger, user.Id);
        return AuthResult.Success<UserProfile>(ToProfile(user));
    }

    public async Task<AuthResult<AuthSession>> LoginAsync(
        LoginRequest request, string? clientIp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var ip = clientIp ?? UnknownIp;
        var login = User.Normalize(request.UserNameOrEmail);

        // User names cannot contain '@', so a value matches at most one account.
        var user = await _dbContext.Users.SingleOrDefaultAsync(
            u => !u.IsDeleted && (u.NormalizedEmail == login || u.NormalizedUserName == login),
            cancellationToken);

        if (user is null)
        {
            _passwordHasher.Verify(DummyPasswordHash.Value, request.Password);
            InfrastructureLog.LoginFailedUnknownAccount(_logger, ip);
            return AuthResult.Failure<AuthSession>(AuthError.InvalidCredentials);
        }

        var now = _timeProvider.GetUtcNow();
        if (IsLockedOut(user, now))
        {
            // Same work and same answer as a wrong password: the lockout is not revealed.
            _passwordHasher.Verify(DummyPasswordHash.Value, request.Password);
            InfrastructureLog.LoginWhileLockedOut(_logger, user.Id, ip);
            return AuthResult.Failure<AuthSession>(AuthError.InvalidCredentials);
        }

        var check = _passwordHasher.Verify(user.PasswordHash, request.Password);
        if (check == PasswordCheckResult.Failed)
        {
            var failedCount = await RegisterFailedAttemptAsync(user.Id, now, cancellationToken);
            InfrastructureLog.LoginFailedWrongPassword(_logger, user.Id, ip, failedCount);
            return AuthResult.Failure<AuthSession>(AuthError.InvalidCredentials);
        }

        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        if (check == PasswordCheckResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwordHasher.Hash(request.Password);
        }

        var refreshToken = AddRefreshToken(
            user.Id, familyId: Guid.NewGuid(), now.AddDays(_settings.RefreshTokenDays), ip, now);
        await _dbContext.SaveChangesAsync(cancellationToken);

        InfrastructureLog.LoginSucceeded(_logger, user.Id, ip);
        return AuthResult.Success<AuthSession>(CreateSession(user, refreshToken));
    }

    public async Task<AuthResult<AuthSession>> RefreshAsync(
        string refreshToken, string? clientIp, CancellationToken cancellationToken)
    {
        if (!IsPlausibleToken(refreshToken))
        {
            return AuthResult.Failure<AuthSession>(AuthError.InvalidRefreshToken);
        }

        var tokenHash = RefreshTokenGenerator.Hash(refreshToken);
        var stored = await _dbContext.RefreshTokens
            .Include(r => r.User)
            .SingleOrDefaultAsync(r => r.TokenHash == tokenHash, cancellationToken);
        if (stored?.User is null)
        {
            return AuthResult.Failure<AuthSession>(AuthError.InvalidRefreshToken);
        }

        var now = _timeProvider.GetUtcNow();
        if (stored.RevokedAt is not null)
        {
            if (stored.RevokedReason == RefreshTokenRevocation.Rotated)
            {
                // A rotated token was presented again: either it was stolen or the client is broken.
                // End the whole session so that whoever holds the newer token is logged out as well.
                await RevokeFamilyAsync(stored, RefreshTokenRevocation.ReuseDetected, now, cancellationToken);
            }

            return AuthResult.Failure<AuthSession>(AuthError.InvalidRefreshToken);
        }

        var user = stored.User;
        if (stored.ExpiresAt <= now || user.IsDeleted || IsLockedOut(user, now))
        {
            return AuthResult.Failure<AuthSession>(AuthError.InvalidRefreshToken);
        }

        // Atomic "check and revoke": if two requests use the same token at once, only one can win.
        var newTokenId = Guid.NewGuid();
        var rotated = await _dbContext.RefreshTokens
            .Where(r => r.Id == stored.Id && r.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(r => r.RevokedAt, now)
                    .SetProperty(r => r.RevokedReason, RefreshTokenRevocation.Rotated)
                    .SetProperty(r => r.ReplacedByTokenId, newTokenId),
                cancellationToken);
        if (rotated == 0)
        {
            await RevokeFamilyAsync(stored, RefreshTokenRevocation.ReuseDetected, now, cancellationToken);
            return AuthResult.Failure<AuthSession>(AuthError.InvalidRefreshToken);
        }

        // The family keeps its original expiry: rotation never extends a session.
        var newToken = AddRefreshToken(user.Id, stored.FamilyId, stored.ExpiresAt, clientIp ?? UnknownIp, now, newTokenId);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return AuthResult.Success<AuthSession>(CreateSession(user, newToken));
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        if (!IsPlausibleToken(refreshToken))
        {
            return;
        }

        var tokenHash = RefreshTokenGenerator.Hash(refreshToken);
        var stored = await _dbContext.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.TokenHash == tokenHash, cancellationToken);
        if (stored is null)
        {
            return;
        }

        await RevokeFamilyAsync(stored, RefreshTokenRevocation.Logout, _timeProvider.GetUtcNow(), cancellationToken);
        InfrastructureLog.LoggedOut(_logger, stored.UserId);
    }

    public async Task<AuthResult<bool>> ChangePasswordAsync(
        Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await _dbContext.Users.SingleOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, cancellationToken);
        if (user is null)
        {
            return AuthResult.Failure<bool>(AuthError.UserNotFound);
        }

        var now = _timeProvider.GetUtcNow();
        if (IsLockedOut(user, now)
            || _passwordHasher.Verify(user.PasswordHash, request.CurrentPassword) == PasswordCheckResult.Failed)
        {
            // Counts towards the lockout, so a stolen access token cannot be used to guess the password.
            await RegisterFailedAttemptAsync(user.Id, now, cancellationToken);
            InfrastructureLog.PasswordChangeFailed(_logger, user.Id);
            return AuthResult.Failure<bool>(AuthError.IncorrectCurrentPassword);
        }

        if (PasswordRules.ContainsPersonalInfo(request.NewPassword, user.UserName, user.Email))
        {
            return AuthResult.Failure<bool>(AuthError.PasswordContainsPersonalInfo);
        }

        user.PasswordHash = _passwordHasher.Hash(request.NewPassword);
        user.AccessFailedCount = 0;
        await _dbContext.SaveChangesAsync(cancellationToken);

        // Every existing session (on every device) must log in again with the new password.
        var revoked = await _dbContext.RefreshTokens
            .Where(r => r.UserId == user.Id && r.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(r => r.RevokedAt, now)
                    .SetProperty(r => r.RevokedReason, RefreshTokenRevocation.PasswordChanged),
                cancellationToken);

        InfrastructureLog.PasswordChanged(_logger, user.Id, revoked);
        return AuthResult.Success<bool>(true);
    }

    private static bool IsLockedOut(User user, DateTimeOffset now) => user.LockoutEnd is { } end && end > now;

    private static bool IsPlausibleToken([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? token) =>
        !string.IsNullOrWhiteSpace(token) && token.Length <= RefreshTokenGenerator.MaxTokenLength;

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };

    private static UserProfile ToProfile(User user) =>
        new(user.Id, user.FullName, user.Email, user.UserName, user.Role);

    /// <summary>Increments the counter in one statement and locks the account when the limit is reached.</summary>
    private async Task<int> RegisterFailedAttemptAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await _dbContext.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount + 1),
                cancellationToken);

        var lockoutEnd = now.AddMinutes(_settings.LockoutMinutes);
        var lockedOut = await _dbContext.Users
            .Where(u => u.Id == userId && u.AccessFailedCount >= _settings.MaxFailedAccessAttempts)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(u => u.LockoutEnd, lockoutEnd)
                    .SetProperty(u => u.AccessFailedCount, 0),
                cancellationToken);

        if (lockedOut > 0)
        {
            InfrastructureLog.AccountLockedOut(_logger, userId, lockoutEnd);
            return _settings.MaxFailedAccessAttempts;
        }

        return await _dbContext.Users
            .Where(u => u.Id == userId)
            .Select(u => u.AccessFailedCount)
            .SingleAsync(cancellationToken);
    }

    private async Task RevokeFamilyAsync(
        RefreshToken token, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await _dbContext.RefreshTokens
            .Where(r => r.FamilyId == token.FamilyId && r.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(r => r.RevokedAt, now)
                    .SetProperty(r => r.RevokedReason, reason),
                cancellationToken);

        if (reason == RefreshTokenRevocation.ReuseDetected)
        {
            InfrastructureLog.RefreshTokenReuseDetected(_logger, token.UserId, token.FamilyId);
        }
    }

    private IssuedRefreshToken AddRefreshToken(
        Guid userId, Guid familyId, DateTimeOffset expiresAt, string clientIp, DateTimeOffset now, Guid? id = null)
    {
        var rawToken = RefreshTokenGenerator.CreateToken();
        _dbContext.RefreshTokens.Add(new RefreshToken
        {
            Id = id ?? Guid.NewGuid(),
            UserId = userId,
            TokenHash = RefreshTokenGenerator.Hash(rawToken),
            FamilyId = familyId,
            CreatedAt = now,
            CreatedByIp = clientIp.Length > RefreshToken.IpAddressMaxLength
                ? clientIp[..RefreshToken.IpAddressMaxLength]
                : clientIp,
            ExpiresAt = expiresAt,
        });

        return new IssuedRefreshToken(rawToken, expiresAt);
    }

    private AuthSession CreateSession(User user, IssuedRefreshToken refreshToken) =>
        new(_accessTokenIssuer.Issue(user), refreshToken.Token, refreshToken.ExpiresAt, ToProfile(user));

    private sealed record IssuedRefreshToken(string Token, DateTimeOffset ExpiresAt);
}

/// <summary>Reasons stored in <see cref="RefreshToken.RevokedReason"/>.</summary>
internal static class RefreshTokenRevocation
{
    public const string Rotated = "Rotated";
    public const string ReuseDetected = "Reuse detected";
    public const string Logout = "Logout";
    public const string PasswordChanged = "Password changed";
}
