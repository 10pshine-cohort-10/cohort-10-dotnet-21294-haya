using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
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

        // User names cannot contain '@' and e-mail addresses always do, so the value is looked up in one
        // column only and can never match two accounts.
        var users = _dbContext.Users.AsNoTracking().Where(u => !u.IsDeleted);
        users = login.Contains('@', StringComparison.Ordinal)
            ? users.Where(u => u.NormalizedEmail == login)
            : users.Where(u => u.NormalizedUserName == login);
        var user = await users.SingleOrDefaultAsync(cancellationToken);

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

        var verifiedHash = user.PasswordHash;
        var storedHash = check == PasswordCheckResult.SuccessRehashNeeded
            ? _passwordHasher.Hash(request.Password)
            : verifiedHash;

        var session = await InUserTransactionAsync(
            async ct =>
            {
                // Locks the user row and confirms in the same statement that the password verified above is still
                // the current one. A password change running at the same time either finishes first (then this
                // matches no row and the login fails) or waits for this login and then revokes its session.
                var current = await _dbContext.Users
                    .Where(u => u.Id == user.Id
                        && !u.IsDeleted
                        && u.PasswordHash == verifiedHash
                        && (u.LockoutEnd == null || u.LockoutEnd <= now))
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(u => u.AccessFailedCount, 0)
                            .SetProperty(u => u.LockoutEnd, (DateTimeOffset?)null)
                            .SetProperty(u => u.PasswordHash, storedHash),
                        ct);
                if (current == 0)
                {
                    return null;
                }

                var issued = AddRefreshToken(
                    user.Id, familyId: Guid.NewGuid(), now.AddDays(_settings.RefreshTokenDays), ip, now);
                await _dbContext.SaveChangesAsync(ct);

                // Issued while the user row is still locked, so a password change cannot commit before this access
                // token exists: it is then one of the tokens that were issued before the change.
                return CreateSession(user, issued);
            },
            SessionWasSavedAsync,
            cancellationToken);

        if (session is null)
        {
            InfrastructureLog.LoginRejectedCredentialsChanged(_logger, user.Id, ip);
            return AuthResult.Failure<AuthSession>(AuthError.InvalidCredentials);
        }

        InfrastructureLog.LoginSucceeded(_logger, user.Id, ip);
        return AuthResult.Success(session);
    }

    public async Task<AuthResult<AuthSession>> RefreshAsync(
        string refreshToken, string? clientIp, CancellationToken cancellationToken)
    {
        if (!IsPlausibleToken(refreshToken))
        {
            return AuthResult.Failure<AuthSession>(AuthError.InvalidRefreshToken);
        }

        var tokenHash = RefreshTokenGenerator.Hash(refreshToken);
        var owner = await _dbContext.RefreshTokens
            .AsNoTracking()
            .Where(r => r.TokenHash == tokenHash)
            .Select(r => (Guid?)r.UserId)
            .SingleOrDefaultAsync(cancellationToken);
        if (owner is not { } userId)
        {
            return AuthResult.Failure<AuthSession>(AuthError.InvalidRefreshToken);
        }

        var session = await InUserTransactionAsync(
            async ct =>
            {
                // Everything below runs while this user's row is locked, so rotation, reuse detection, logout and
                // password change for the same user happen one after another, never interleaved.
                if (!await LockUserAsync(userId, ct))
                {
                    return null;
                }

                var stored = await _dbContext.RefreshTokens
                    .AsNoTracking()
                    .Include(r => r.User)
                    .SingleAsync(r => r.TokenHash == tokenHash, ct);

                var now = _timeProvider.GetUtcNow();
                if (stored.RevokedAt is not null)
                {
                    if (stored.RevokedReason == RefreshTokenRevocation.Rotated)
                    {
                        // A rotated token was presented again: either it was stolen or the client is broken.
                        // End the whole session so that whoever holds the newer token is logged out as well.
                        await RevokeFamilyAsync(stored, RefreshTokenRevocation.ReuseDetected, now, ct);
                    }

                    return null;
                }

                var user = stored.User!;
                if (stored.ExpiresAt <= now || user.IsDeleted || IsLockedOut(user, now))
                {
                    return null;
                }

                // Conditional "check and revoke": only one request can rotate a token.
                var newTokenId = Guid.NewGuid();
                var rotated = await _dbContext.RefreshTokens
                    .Where(r => r.Id == stored.Id && r.RevokedAt == null)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(r => r.RevokedAt, now)
                            .SetProperty(r => r.RevokedReason, RefreshTokenRevocation.Rotated)
                            .SetProperty(r => r.ReplacedByTokenId, newTokenId),
                        ct);
                if (rotated == 0)
                {
                    await RevokeFamilyAsync(stored, RefreshTokenRevocation.ReuseDetected, now, ct);
                    return null;
                }

                // The family keeps its original expiry: rotation never extends a session. The replacement is saved
                // in the same transaction, so a failure here also undoes the rotation above.
                var newToken = AddRefreshToken(
                    user.Id, stored.FamilyId, stored.ExpiresAt, clientIp ?? UnknownIp, now, newTokenId);
                await _dbContext.SaveChangesAsync(ct);
                return CreateSession(user, newToken);
            },
            SessionWasSavedAsync,
            cancellationToken);

        return session is null
            ? AuthResult.Failure<AuthSession>(AuthError.InvalidRefreshToken)
            : AuthResult.Success<AuthSession>(session);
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

        await InUserTransactionAsync(
            async ct =>
            {
                // The user lock makes a refresh that is rotating this family finish first, so its replacement
                // token is revoked here as well.
                await LockUserAsync(stored.UserId, ct);
                await RevokeFamilyAsync(stored, RefreshTokenRevocation.Logout, _timeProvider.GetUtcNow(), ct);
                return true;
            },
            // Revoking again is harmless, so a retry may simply run the work once more.
            static (_, _) => Task.FromResult(false),
            cancellationToken);

        InfrastructureLog.LoggedOut(_logger, stored.UserId);
    }

    public async Task<AuthResult<bool>> ChangePasswordAsync(
        Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await _dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, cancellationToken);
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

        var verifiedHash = user.PasswordHash;
        var newHash = _passwordHasher.Hash(request.NewPassword);

        // The new password and the revocation of every session commit together or not at all.
        var revoked = await InUserTransactionAsync(
            async ct =>
            {
                // Locks the user row; matches nothing if the password changed since it was verified above.
                var updated = await _dbContext.Users
                    .Where(u => u.Id == userId && !u.IsDeleted && u.PasswordHash == verifiedHash)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(u => u.PasswordHash, newHash)
                            .SetProperty(u => u.AccessFailedCount, 0)
                            .SetProperty(u => u.UpdatedAt, now)
                            .SetProperty(u => u.UpdatedBy, userId),
                        ct);
                if (updated == 0)
                {
                    return (int?)null;
                }

                // Every existing refresh session (on every device) must log in again with the new password.
                return await _dbContext.RefreshTokens
                    .Where(r => r.UserId == userId && r.RevokedAt == null)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(r => r.RevokedAt, now)
                            .SetProperty(r => r.RevokedReason, RefreshTokenRevocation.PasswordChanged),
                        ct);
            },
            async (_, ct) => await _dbContext.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == userId && u.PasswordHash == newHash, ct),
            cancellationToken);

        if (revoked is null)
        {
            InfrastructureLog.PasswordChangeFailed(_logger, userId);
            return AuthResult.Failure<bool>(AuthError.IncorrectCurrentPassword);
        }

        InfrastructureLog.PasswordChanged(_logger, userId, revoked.Value);
        return AuthResult.Success<bool>(true);
    }

    public async Task<bool> IsRefreshTokenOwnedByAsync(
        string? refreshToken, Guid userId, CancellationToken cancellationToken)
    {
        if (!IsPlausibleToken(refreshToken))
        {
            return false;
        }

        var tokenHash = RefreshTokenGenerator.Hash(refreshToken);
        return await _dbContext.RefreshTokens
            .AnyAsync(r => r.TokenHash == tokenHash && r.UserId == userId, cancellationToken);
    }

    private static bool IsLockedOut(User user, DateTimeOffset now) => user.LockoutEnd is { } end && end > now;

    private static bool IsPlausibleToken([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? token) =>
        !string.IsNullOrWhiteSpace(token) && token.Length <= RefreshTokenGenerator.MaxTokenLength;

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };

    private static UserProfile ToProfile(User user) =>
        new(user.Id, user.FullName, user.Email, user.UserName, user.Role);

    /// <summary>
    /// Counts a failed attempt and, when the limit is reached, locks the account, all in one UPDATE statement.
    /// SQL Server evaluates every SET expression against the old row, so the counter and the lockout can never
    /// be left half-applied (for example by a crash between two statements).
    /// </summary>
    private async Task<int> RegisterFailedAttemptAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var max = _settings.MaxFailedAccessAttempts;
        var lockoutEnd = now.AddMinutes(_settings.LockoutMinutes);

        await _dbContext.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount + 1 >= max ? 0 : u.AccessFailedCount + 1)
                    .SetProperty(u => u.LockoutEnd, u => u.AccessFailedCount + 1 >= max ? lockoutEnd : u.LockoutEnd),
                cancellationToken);

        var state = await _dbContext.Users
            .Where(u => u.Id == userId)
            .Select(u => new { u.AccessFailedCount, u.LockoutEnd })
            .SingleAsync(cancellationToken);

        if (state.LockoutEnd == lockoutEnd)
        {
            InfrastructureLog.AccountLockedOut(_logger, userId, lockoutEnd);
            return max;
        }

        return state.AccessFailedCount;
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

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction through the configured execution strategy (so transient
    /// SQL errors retry the whole unit). The work must start by locking the user's row; that lock serializes all
    /// session changes of one user.
    /// </summary>
    /// <param name="work">The unit of work. It may run more than once, so it must not have effects outside the database.</param>
    /// <param name="wasCommitted">
    /// Called when a transient error happens after <paramref name="work"/> finished, that is while committing.
    /// SQL Server may then have committed without the acknowledgement reaching us. Running the work again would
    /// act on its own committed changes (for example treat its own rotation as token reuse), so this callback
    /// checks the database for the attempt's effect instead; when it is there, the attempt's result is returned.
    /// </param>
    private Task<T> InUserTransactionAsync<T>(
        Func<CancellationToken, Task<T>> work,
        Func<T, CancellationToken, Task<bool>> wasCommitted,
        CancellationToken cancellationToken)
    {
        var strategy = _dbContext.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(
            new TransactionAttempt<T>(),
            async (context, attempt, ct) =>
            {
                attempt.Reset();
                context.ChangeTracker.Clear();
                await using var transaction = await context.Database.BeginTransactionAsync(ct);
                var result = await work(ct);
                attempt.Finish(result);
                await transaction.CommitAsync(ct);
                return result;
            },
            async (context, attempt, ct) =>
            {
                context.ChangeTracker.Clear();
                return attempt.IsFinished && await wasCommitted(attempt.Result!, ct)
                    ? new ExecutionResult<T>(successful: true, attempt.Result!)
                    : new ExecutionResult<T>(successful: false, default!);
            },
            cancellationToken);
    }

    /// <summary>A session result was committed when its refresh token row exists.</summary>
    private async Task<bool> SessionWasSavedAsync(AuthSession? session, CancellationToken cancellationToken)
    {
        if (session is null)
        {
            // Nothing that matters was written (or only a revocation, which is safe to repeat).
            return false;
        }

        var tokenHash = RefreshTokenGenerator.Hash(session.RefreshToken);
        return await _dbContext.RefreshTokens.AsNoTracking().AnyAsync(r => r.TokenHash == tokenHash, cancellationToken);
    }

    /// <summary>
    /// Takes an exclusive lock on the user's row until the transaction ends. The no-op update is how SQL Server
    /// takes the lock with plain LINQ (no raw SQL). Returns false when the user does not exist.
    /// </summary>
    private async Task<bool> LockUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount),
                cancellationToken) > 0;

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

    /// <summary>Remembers whether the current attempt finished its work, and with which result.</summary>
    private sealed class TransactionAttempt<T>
    {
        public bool IsFinished { get; private set; }

        public T? Result { get; private set; }

        public void Reset()
        {
            IsFinished = false;
            Result = default;
        }

        public void Finish(T result)
        {
            Result = result;
            IsFinished = true;
        }
    }
}

/// <summary>Reasons stored in <see cref="RefreshToken.RevokedReason"/>.</summary>
internal static class RefreshTokenRevocation
{
    public const string Rotated = "Rotated";
    public const string ReuseDetected = "Reuse detected";
    public const string Logout = "Logout";
    public const string PasswordChanged = "Password changed";
}
