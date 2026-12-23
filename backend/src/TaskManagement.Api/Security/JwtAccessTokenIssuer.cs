using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TaskManagement.Api.Options;
using TaskManagement.Application.Abstractions;
using TaskManagement.Application.Auth;
using TaskManagement.Domain.Entities;

namespace TaskManagement.Api.Security;

/// <summary>Issues short-lived HMAC-SHA256 signed JWTs. Tokens carry only ids and the role, no personal data.</summary>
internal sealed class JwtAccessTokenIssuer(IOptions<JwtSettings> jwtSettings, TimeProvider timeProvider) : IAccessTokenIssuer
{
    private readonly JwtSettings _settings = (jwtSettings ?? throw new ArgumentNullException(nameof(jwtSettings))).Value;
    private readonly TimeProvider _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    public AccessToken Issue(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var now = _timeProvider.GetUtcNow();
        var expiresAt = now.AddMinutes(_settings.AccessTokenMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _settings.Issuer,
            Audience = _settings.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(_settings.GetSigningKeyBytes()), SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity(
            [
                new Claim(AuthClaims.Subject, user.Id.ToString()),
                new Claim(AuthClaims.TokenId, Guid.NewGuid().ToString()),
                new Claim(AuthClaims.Name, user.UserName),
                new Claim(AuthClaims.Role, user.Role.ToString()),
            ]),
        };

        return new AccessToken(_handler.CreateToken(descriptor), expiresAt);
    }
}

/// <summary>Short JWT claim names. Inbound claim mapping is disabled, so these names are used as-is.</summary>
public static class AuthClaims
{
    public const string Subject = JwtRegisteredClaimNames.Sub;
    public const string TokenId = JwtRegisteredClaimNames.Jti;
    public const string Name = "name";
    public const string Role = "role";
}
