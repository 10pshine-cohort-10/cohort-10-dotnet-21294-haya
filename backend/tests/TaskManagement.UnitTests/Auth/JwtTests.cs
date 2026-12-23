using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TaskManagement.Api.Options;
using TaskManagement.Api.Security;
using TaskManagement.Domain.Entities;
using TaskManagement.Domain.Enums;
using Opts = Microsoft.Extensions.Options.Options;

namespace TaskManagement.UnitTests.Auth;

public class JwtTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    private static readonly JwtSettings Settings = new()
    {
        Issuer = "TaskManagement.Api",
        Audience = "TaskManagement.Client",
        SigningKey = new string('k', 48),
        AccessTokenMinutes = 15,
    };

    [Fact]
    public void Issue_CreatesTokenWithIdRoleAndShortLifetime()
    {
        var user = NewUser(UserRole.Admin);
        var issuer = new JwtAccessTokenIssuer(Opts.Create(Settings), new FixedTimeProvider(Now));

        var token = issuer.Issue(user);

        Assert.Equal(Now.AddMinutes(15), token.ExpiresAt);
        var jwt = new JsonWebToken(token.Token);
        Assert.Equal(user.Id.ToString(), jwt.Subject);
        Assert.Equal("Admin", jwt.GetClaim("role").Value);
        Assert.Equal(user.UserName, jwt.GetClaim("name").Value);
        Assert.False(string.IsNullOrEmpty(jwt.Id));
        Assert.Equal(SecurityAlgorithms.HmacSha256, jwt.Alg);
        Assert.Equal(Now.UtcDateTime, jwt.ValidFrom);
        Assert.Equal(Now.AddMinutes(15).UtcDateTime, jwt.ValidTo);

        // No personal data (e-mail, full name) and never the password hash.
        // Checks every decoded claim value, whatever the claim is called.
        Assert.False(jwt.TryGetClaim("email", out _));
        Assert.DoesNotContain(jwt.Claims, c =>
            c.Value.Contains(user.Email, StringComparison.OrdinalIgnoreCase)
            || c.Value.Contains(user.FullName, StringComparison.OrdinalIgnoreCase)
            || c.Value.Contains(user.PasswordHash, StringComparison.Ordinal));
    }

    [Fact]
    public void Issue_GivesEveryTokenAUniqueId()
    {
        var issuer = new JwtAccessTokenIssuer(Opts.Create(Settings), new FixedTimeProvider(Now));
        var user = NewUser(UserRole.User);

        Assert.NotEqual(new JsonWebToken(issuer.Issue(user).Token).Id, new JsonWebToken(issuer.Issue(user).Token).Id);
    }

    [Fact]
    public void BearerOptions_ValidateEverythingStrictly()
    {
        var options = new JwtBearerOptions();

        new ConfigureJwtBearerOptions(Opts.Create(Settings)).Configure(JwtBearerDefaults.AuthenticationScheme, options);

        var parameters = options.TokenValidationParameters;
        Assert.False(options.MapInboundClaims);
        Assert.True(parameters.ValidateIssuer);
        Assert.True(parameters.ValidateAudience);
        Assert.True(parameters.ValidateLifetime);
        Assert.True(parameters.ValidateIssuerSigningKey);
        Assert.True(parameters.RequireExpirationTime);
        Assert.True(parameters.RequireSignedTokens);
        Assert.Equal([SecurityAlgorithms.HmacSha256], parameters.ValidAlgorithms);
        Assert.True(parameters.ClockSkew <= TimeSpan.FromMinutes(1));
        Assert.Equal("role", parameters.RoleClaimType);
    }

    [Fact]
    public void BearerOptions_IgnoreOtherSchemes()
    {
        var options = new JwtBearerOptions();

        new ConfigureJwtBearerOptions(Opts.Create(Settings)).Configure("other", options);

        Assert.Null(options.TokenValidationParameters.ValidIssuer);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("only-thirty-one-bytes-long-key!")]
    public void Settings_RejectMissingOrShortKeys(string key)
    {
        var settings = new JwtSettings { Issuer = "i", Audience = "a", SigningKey = key };

        var results = Validate(settings);

        var error = Assert.Single(results);
        Assert.Contains("Jwt:SigningKey", error.ErrorMessage, StringComparison.Ordinal);
        if (!string.IsNullOrWhiteSpace(key))
        {
            Assert.DoesNotContain(key, error.ErrorMessage, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Settings_AcceptA256BitKey() =>
        Assert.Empty(Validate(Settings));

    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public void Settings_RejectUnsafeLifetimes(int minutes)
    {
        var settings = new JwtSettings { Issuer = "i", Audience = "a", SigningKey = Settings.SigningKey, AccessTokenMinutes = minutes };

        Assert.NotEmpty(Validate(settings));
    }

    private static List<ValidationResult> Validate(JwtSettings settings)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(settings, new ValidationContext(settings), results, validateAllProperties: true);
        return results;
    }

    private static User NewUser(UserRole role) => new()
    {
        Id = Guid.NewGuid(),
        FullName = "Test User",
        Email = "test@example.com",
        NormalizedEmail = "TEST@EXAMPLE.COM",
        UserName = "test.user",
        NormalizedUserName = "TEST.USER",
        PasswordHash = "hash",
        Role = role,
    };

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
