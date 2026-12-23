using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace TaskManagement.IntegrationTests.Infrastructure;

/// <summary>Builds access tokens directly, including deliberately invalid ones for negative tests.</summary>
public static class TestTokens
{
    public const string Issuer = "TaskManagement.Api";
    public const string Audience = "TaskManagement.Client";

    public static string Create(
        string signingKey,
        Guid? userId = null,
        string role = "User",
        DateTimeOffset? issuedAt = null,
        TimeSpan? lifetime = null,
        string issuer = Issuer,
        string audience = Audience,
        string algorithm = SecurityAlgorithms.HmacSha256)
    {
        var now = issuedAt ?? DateTimeOffset.UtcNow;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = now.Add(lifetime ?? TimeSpan.FromMinutes(15)).UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), algorithm),
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", (userId ?? Guid.NewGuid()).ToString()),
                new Claim("name", "test-user"),
                new Claim("role", role),
            ]),
        };

        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(descriptor);
    }

    /// <summary>An unsigned token ("alg": "none") that must always be rejected.</summary>
    public static string CreateUnsigned(Guid? userId = null)
    {
        static string Encode(string json) =>
            Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(json));

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var header = Encode("""{"alg":"none","typ":"JWT"}""");
        var payload = Encode(
            $$"""{"sub":"{{userId ?? Guid.NewGuid()}}","role":"Admin","iss":"{{Issuer}}","aud":"{{Audience}}","nbf":{{now}},"exp":{{now + 900}}}""");
        return $"{header}.{payload}.";
    }

    public static HttpClient CreateAuthenticatedClient(this TestApiFactory factory, Guid? userId = null, string role = "User")
    {
        ArgumentNullException.ThrowIfNull(factory);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", Create(factory.JwtSigningKey, userId, role));
        return client;
    }
}
