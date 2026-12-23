using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using TaskManagement.Domain.Enums;
using TaskManagement.IntegrationTests.Infrastructure;

namespace TaskManagement.IntegrationTests;

public class AuthTests(TestApiFactory factory) : IClassFixture<TestApiFactory>
{
    private const string CookieName = "__Secure-refresh_token";
    private const string StrongPassword = "Correct-Horse-Battery-9";

    private readonly HttpClient _client = factory.CreateClient();

    // ---------- Register ----------

    [Fact]
    public async Task Register_CreatesUserWithRoleUser_EvenWhenAdminIsRequested()
    {
        var userName = NewUserName();

        var response = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            fullName = "  Test User  ",
            email = $"{userName}@example.com",
            userName,
            password = StrongPassword,
            role = "Admin",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal("User", json.RootElement.GetProperty("role").GetString());
        Assert.Equal("Test User", json.RootElement.GetProperty("fullName").GetString());
        Assert.False(json.RootElement.TryGetProperty("passwordHash", out _));

        await using var db = factory.CreateRawDbContext();
        var user = await db.Users.SingleAsync(u => u.UserName == userName);
        Assert.Equal(UserRole.User, user.Role);
        Assert.NotEqual(StrongPassword, user.PasswordHash);
        Assert.DoesNotContain(StrongPassword, user.PasswordHash, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Register_ReturnsConflict_ForDuplicateEmailOrUserName_IgnoringCase()
    {
        var (userName, email, _) = await RegisterAsync();

        var sameEmail = await PostRegisterAsync(NewUserName(), email.ToUpperInvariant(), StrongPassword);
        var sameUserName = await PostRegisterAsync(userName.ToUpperInvariant(), $"{NewUserName()}@example.com", StrongPassword);

        Assert.Equal(HttpStatusCode.Conflict, sameEmail.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, sameUserName.StatusCode);
    }

    [Theory]
    [InlineData("Short-1")]                    // too short
    [InlineData("password1234")]               // common password
    [InlineData("aaaaaaaaaaaaaaaa")]           // too few different characters
    [InlineData("            ")]               // only spaces
    [InlineData("{USER}-Strong-Pass-42")]      // contains the user name
    public async Task Register_RejectsWeakPasswords(string password)
    {
        var userName = NewUserName();

        var response = await PostRegisterAsync(userName, $"{userName}@example.com", password.Replace("{USER}", userName, StringComparison.Ordinal));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.True(json.RootElement.GetProperty("errors").TryGetProperty("password", out _));
    }

    [Theory]
    [InlineData("not-an-email", "valid_name")]
    [InlineData("Name <a@example.com>", "valid_name")]
    [InlineData("a@example.com", "x")]
    [InlineData("a@example.com", "bad name")]
    [InlineData("a@example.com", "name'; DROP TABLE Users;--")]
    public async Task Register_RejectsInvalidEmailOrUserName(string email, string userName)
    {
        var response = await PostRegisterAsync(userName, email, StrongPassword);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---------- Login ----------

    [Fact]
    public async Task Login_WithUserNameOrEmail_ReturnsAccessTokenAndSecureRefreshCookie()
    {
        var (userName, email, password) = await RegisterAsync();

        foreach (var login in new[] { userName, email.ToUpperInvariant() })
        {
            var response = await LoginAsync(login, password);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = await ReadJsonAsync(response);
            Assert.Equal("Bearer", json.RootElement.GetProperty("tokenType").GetString());
            Assert.False(string.IsNullOrEmpty(json.RootElement.GetProperty("accessToken").GetString()));
            Assert.Equal(userName, json.RootElement.GetProperty("user").GetProperty("userName").GetString());
            Assert.False(json.RootElement.TryGetProperty("refreshToken", out _));

            var cookie = GetRefreshCookie(response);
            Assert.True(cookie.HttpOnly);
            Assert.True(cookie.Secure);
            Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, cookie.SameSite);
            Assert.Equal("/api/v1/auth", cookie.Path.ToString());

            // Only a hash of the refresh token is stored.
            await using var db = factory.CreateRawDbContext();
            var raw = cookie.Value.ToString();
            Assert.False(await db.RefreshTokens.AnyAsync(r => r.TokenHash == raw));
        }
    }

    [Fact]
    public async Task Login_ReturnsSameGenericError_ForWrongPasswordAndUnknownAccount()
    {
        var (userName, _, _) = await RegisterAsync();

        var wrongPassword = await LoginAsync(userName, "Wrong-Password-123");
        var unknownUser = await LoginAsync(NewUserName(), "Wrong-Password-123");

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);
        Assert.Equal(await TitleAsync(wrongPassword), await TitleAsync(unknownUser));
        Assert.False(wrongPassword.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Login_LocksAccount_AfterTooManyFailures_EvenWithTheCorrectPassword()
    {
        var (userName, _, password) = await RegisterAsync();

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(userName, $"Wrong-Password-{i}00")).StatusCode);
        }

        var correct = await LoginAsync(userName, password);

        Assert.Equal(HttpStatusCode.Unauthorized, correct.StatusCode);
        await using var db = factory.CreateRawDbContext();
        var user = await db.Users.SingleAsync(u => u.UserName == userName);
        Assert.NotNull(user.LockoutEnd);
        Assert.True(user.LockoutEnd > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Login_ResetsFailedCount_AfterSuccess()
    {
        var (userName, _, password) = await RegisterAsync();
        await LoginAsync(userName, "Wrong-Password-123");

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(userName, password)).StatusCode);

        await using var db = factory.CreateRawDbContext();
        Assert.Equal(0, (await db.Users.SingleAsync(u => u.UserName == userName)).AccessFailedCount);
    }

    [Fact]
    public async Task Login_RejectsEmptyBody()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/login", new { userNameOrEmail = "", password = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---------- Access tokens ----------

    [Fact]
    public async Task AccessToken_FromLogin_GrantsAccessToProtectedEndpoints()
    {
        var (userName, _, password) = await RegisterAsync();
        var accessToken = await AccessTokenAsync(await LoginAsync(userName, password));

        using var request = new HttpRequestMessage(HttpMethod.Get, "/test/secure/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal("User", json.RootElement.GetProperty("role").GetString());
        Assert.False(json.RootElement.GetProperty("isAdmin").GetBoolean());
    }

    [Fact]
    public async Task ProtectedEndpoint_WithoutToken_Returns401ProblemDetails()
    {
        var response = await _client.GetAsync(new Uri("/test/secure/me", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    public static TheoryData<string> InvalidTokenKinds() =>
        ["expired", "wrong-key", "wrong-issuer", "wrong-audience", "unsigned", "garbage", "hs512"];

    [Theory]
    [MemberData(nameof(InvalidTokenKinds))]
    public async Task ProtectedEndpoint_RejectsInvalidTokens(string kind)
    {
        var key = factory.JwtSigningKey;
        var token = kind switch
        {
            "expired" => TestTokens.Create(key, issuedAt: DateTimeOffset.UtcNow.AddHours(-1), lifetime: TimeSpan.FromMinutes(15)),
            "wrong-key" => TestTokens.Create(Convert.ToBase64String(new byte[48])),
            "wrong-issuer" => TestTokens.Create(key, issuer: "https://evil.example"),
            "wrong-audience" => TestTokens.Create(key, audience: "another-app"),
            "unsigned" => TestTokens.CreateUnsigned(),
            "hs512" => TestTokens.Create(key + key, algorithm: SecurityAlgorithms.HmacSha512),
            _ => "not.a.jwt",
        };

        using var request = new HttpRequestMessage(HttpMethod.Get, "/test/secure/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------- Refresh ----------

    [Fact]
    public async Task Refresh_RotatesTheRefreshToken_AndIssuesANewAccessToken()
    {
        var (userName, _, password) = await RegisterAsync();
        var first = GetRefreshCookie(await LoginAsync(userName, password)).Value.ToString();

        var response = await PostWithCookieAsync("/api/v1/auth/refresh", first);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var second = GetRefreshCookie(response).Value.ToString();
        Assert.NotEqual(first, second);
        Assert.False(string.IsNullOrEmpty(await AccessTokenAsync(response)));
    }

    [Fact]
    public async Task Refresh_ReuseOfARotatedToken_RevokesTheWholeSession()
    {
        var (userName, _, password) = await RegisterAsync();
        var first = GetRefreshCookie(await LoginAsync(userName, password)).Value.ToString();
        var second = GetRefreshCookie(await PostWithCookieAsync("/api/v1/auth/refresh", first)).Value.ToString();

        var reuse = await PostWithCookieAsync("/api/v1/auth/refresh", first);
        var afterReuse = await PostWithCookieAsync("/api/v1/auth/refresh", second);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode);
    }

    [Fact]
    public async Task Refresh_SameTokenUsedInParallel_SucceedsAtMostOnce()
    {
        var (userName, _, password) = await RegisterAsync();
        var token = GetRefreshCookie(await LoginAsync(userName, password)).Value.ToString();

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => PostWithCookieAsync("/api/v1/auth/refresh", token)));

        Assert.True(responses.Count(r => r.StatusCode == HttpStatusCode.OK) <= 1);
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized }));
    }

    [Fact]
    public async Task RefreshAndLogoutAtTheSameTime_LeaveNoActiveTokenInTheSession()
    {
        for (var round = 0; round < 5; round++)
        {
            var (userName, _, password) = await RegisterAsync();
            var token = GetRefreshCookie(await LoginAsync(userName, password)).Value.ToString();

            var refresh = PostWithCookieAsync("/api/v1/auth/refresh", token);
            var logout = PostWithCookieAsync("/api/v1/auth/logout", token);
            await Task.WhenAll(refresh, logout);

            Assert.Equal(HttpStatusCode.NoContent, (await logout).StatusCode);
            Assert.Contains((await refresh).StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized });

            // Whatever order they ran in, a replacement token created by the refresh must be revoked by the logout.
            Assert.Equal(0, await CountActiveTokensAsync(userName));
        }
    }

    [Fact]
    public async Task ReusedTokenDuringRotation_RevokesTheReplacementToo()
    {
        for (var round = 0; round < 5; round++)
        {
            var (userName, _, password) = await RegisterAsync();
            var token = GetRefreshCookie(await LoginAsync(userName, password)).Value.ToString();

            var responses = await Task.WhenAll(
                Enumerable.Range(0, 3).Select(_ => PostWithCookieAsync("/api/v1/auth/refresh", token)));

            // At most one request can rotate the token; the others reuse it, which ends the whole session,
            // including the replacement that the winning request created.
            Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized }));
            Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.Unauthorized);
            Assert.Equal(0, await CountActiveTokensAsync(userName));
        }
    }

    [Fact]
    public async Task Login_WhenTheCommitAcknowledgementIsLost_ReturnsTheCommittedSession()
    {
        var (userName, _, password) = await RegisterAsync();

        factory.CommitFailures.FailNextCommit();
        var response = await LoginAsync(userName, password);

        Assert.False(factory.CommitFailures.IsArmed);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // No second session from re-running the login, and the returned cookie is the one that was saved.
        Assert.Equal(1, await CountActiveTokensAsync(userName));
        var refresh = await PostWithCookieAsync("/api/v1/auth/refresh", GetRefreshCookie(response).Value.ToString());
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
    }

    [Fact]
    public async Task Refresh_WhenTheCommitAcknowledgementIsLost_IsNotTreatedAsReuse()
    {
        var (userName, _, password) = await RegisterAsync();
        var token = GetRefreshCookie(await LoginAsync(userName, password)).Value.ToString();

        factory.CommitFailures.FailNextCommit();
        var refreshed = await PostWithCookieAsync("/api/v1/auth/refresh", token);

        Assert.False(factory.CommitFailures.IsArmed);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var next = await PostWithCookieAsync("/api/v1/auth/refresh", GetRefreshCookie(refreshed).Value.ToString());
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WhenTheCommitAcknowledgementIsLost_ReportsSuccess()
    {
        var (userName, _, password) = await RegisterAsync();
        var accessToken = await AccessTokenAsync(await LoginAsync(userName, password));
        const string newPassword = "Another-Strong-Passphrase-7";

        factory.CommitFailures.FailNextCommit();
        var response = await ChangePasswordAsync(accessToken, password, newPassword);

        Assert.False(factory.CommitFailures.IsArmed);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(userName, newPassword)).StatusCode);
    }

    [Fact]
    public async Task LoginWithOldPassword_DuringPasswordChange_DoesNotKeepASession()
    {
        for (var round = 0; round < 5; round++)
        {
            var (userName, _, password) = await RegisterAsync();
            var accessToken = await AccessTokenAsync(await LoginAsync(userName, password));

            var results = await Task.WhenAll(
                ChangePasswordAsync(accessToken, password, "Brand-New-Secret-Phrase-7"),
                LoginAsync(userName, password),
                LoginAsync(userName, password));

            // The password change succeeded, so no session that was opened with the old password may survive.
            Assert.Equal(HttpStatusCode.NoContent, results[0].StatusCode);
            Assert.Equal(0, await CountActiveTokensAsync(userName));
        }
    }

    [Fact]
    public async Task Refresh_WithoutCsrfHeader_IsForbidden()
    {
        var (userName, _, password) = await RegisterAsync();
        var token = GetRefreshCookie(await LoginAsync(userName, password)).Value.ToString();

        var response = await PostWithCookieAsync("/api/v1/auth/refresh", token, csrfHeader: false);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown-token")]
    public async Task Refresh_WithMissingOrUnknownToken_Returns401(string? token)
    {
        var response = await PostWithCookieAsync("/api/v1/auth/refresh", token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------- Logout ----------

    [Fact]
    public async Task Logout_RevokesTheSession_AndClearsTheCookie()
    {
        var (userName, _, password) = await RegisterAsync();
        var token = GetRefreshCookie(await LoginAsync(userName, password)).Value.ToString();

        var logout = await PostWithCookieAsync("/api/v1/auth/logout", token);
        var refresh = await PostWithCookieAsync("/api/v1/auth/refresh", token);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var cleared = GetRefreshCookie(logout);
        Assert.True(cleared.Expires < DateTimeOffset.UtcNow);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    // ---------- Change password ----------

    [Fact]
    public async Task ChangePassword_UpdatesPassword_AndRevokesAllSessions()
    {
        var (userName, _, password) = await RegisterAsync();
        var login = await LoginAsync(userName, password);
        var refreshToken = GetRefreshCookie(login).Value.ToString();
        const string newPassword = "Brand-New-Secret-Phrase-7";

        var response = await ChangePasswordAsync(await AccessTokenAsync(login), password, newPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostWithCookieAsync("/api/v1/auth/refresh", refreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(userName, password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(userName, newPassword)).StatusCode);
    }

    [Fact]
    public async Task ChangePassword_ClearsTheCallersOwnRefreshCookie()
    {
        var (userName, _, password) = await RegisterAsync();
        var login = await LoginAsync(userName, password);
        var refreshToken = GetRefreshCookie(login).Value.ToString();

        var response = await ChangePasswordAsync(
            await AccessTokenAsync(login), password, "Brand-New-Secret-Phrase-7", refreshToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(GetRefreshCookie(response).Expires < DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task ChangePassword_KeepsAnotherAccountsCookieInTheSameBrowser()
    {
        // Tab 1 still holds A's access token; tab 2 signed in as B, so the shared cookie slot holds B's token.
        var (userA, _, passwordA) = await RegisterAsync();
        var (userB, _, passwordB) = await RegisterAsync();
        var accessA = await AccessTokenAsync(await LoginAsync(userA, passwordA));
        var cookieB = GetRefreshCookie(await LoginAsync(userB, passwordB)).Value.ToString();

        var response = await ChangePasswordAsync(accessA, passwordA, "Brand-New-Secret-Phrase-7", cookieB);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.OK, (await PostWithCookieAsync("/api/v1/auth/refresh", cookieB)).StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WithWrongCurrentPassword_Returns400()
    {
        var (userName, _, password) = await RegisterAsync();
        var accessToken = await AccessTokenAsync(await LoginAsync(userName, password));

        var response = await ChangePasswordAsync(accessToken, "Not-My-Password-1", "Brand-New-Secret-Phrase-7");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.True(json.RootElement.GetProperty("errors").TryGetProperty("currentPassword", out _));
    }

    [Fact]
    public async Task ChangePassword_RejectsNewPasswordContainingTheUserName()
    {
        var (userName, _, password) = await RegisterAsync();
        var accessToken = await AccessTokenAsync(await LoginAsync(userName, password));

        var response = await ChangePasswordAsync(accessToken, password, $"{userName}-Secret-Phrase-7");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WithoutToken_Returns401()
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/change-password", new
        {
            currentPassword = StrongPassword,
            newPassword = "Brand-New-Secret-Phrase-7",
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------- Helpers ----------

    private static string NewUserName() => $"user_{Guid.NewGuid():N}"[..20];

    private Task<HttpResponseMessage> PostRegisterAsync(string userName, string email, string password) =>
        _client.PostAsJsonAsync("/api/v1/auth/register", new { fullName = "Test User", email, userName, password });

    private async Task<(string UserName, string Email, string Password)> RegisterAsync()
    {
        var userName = NewUserName();
        var email = $"{userName}@example.com";
        var response = await PostRegisterAsync(userName, email, StrongPassword);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (userName, email, StrongPassword);
    }

    private async Task<int> CountActiveTokensAsync(string userName)
    {
        await using var db = factory.CreateRawDbContext();
        return await db.RefreshTokens.CountAsync(r => r.User!.UserName == userName && r.RevokedAt == null);
    }

    private Task<HttpResponseMessage> LoginAsync(string userNameOrEmail, string password) =>
        _client.PostAsJsonAsync("/api/v1/auth/login", new { userNameOrEmail, password });

    private async Task<HttpResponseMessage> PostWithCookieAsync(string path, string? refreshToken, bool csrfHeader = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (refreshToken is not null)
        {
            request.Headers.Add("Cookie", $"{CookieName}={refreshToken}");
        }

        if (csrfHeader)
        {
            request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        }

        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> ChangePasswordAsync(
        string accessToken, string currentPassword, string newPassword, string? refreshToken = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/change-password")
        {
            Content = JsonContent.Create(new { currentPassword, newPassword }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (refreshToken is not null)
        {
            request.Headers.Add("Cookie", $"{CookieName}={refreshToken}");
        }

        return await _client.SendAsync(request);
    }

    private static SetCookieHeaderValue GetRefreshCookie(HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var values), "Set-Cookie header expected");
        var cookie = SetCookieHeaderValue.ParseList([.. values]).SingleOrDefault(c => c.Name == CookieName);
        Assert.NotNull(cookie);
        return cookie;
    }

    private static async Task<string> AccessTokenAsync(HttpResponseMessage response)
    {
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("accessToken").GetString()!;
    }

    private static async Task<string?> TitleAsync(HttpResponseMessage response)
    {
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("title").GetString();
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}

public class AuthRateLimitTests(LowAuthRateLimitApiFactory factory) : IClassFixture<LowAuthRateLimitApiFactory>
{
    [Fact]
    public async Task LoginAttempts_AboveTheLimit_Return429()
    {
        var client = factory.CreateClient();
        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 4; i++)
        {
            var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { userNameOrEmail = "nobody", password = "Wrong-Password-1" });
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized], statuses[..3]);
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[3]);
    }

    [Fact]
    public async Task Refresh_IsNotLimitedByTheStrictLoginLimit()
    {
        var client = factory.CreateClient();
        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 5; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
            request.Headers.Add("X-Requested-With", "XMLHttpRequest");
            statuses.Add((await client.SendAsync(request)).StatusCode);
        }

        Assert.All(statuses, s => Assert.Equal(HttpStatusCode.Unauthorized, s));
    }
}

public class SessionRateLimitTests(LowSessionRateLimitApiFactory factory) : IClassFixture<LowSessionRateLimitApiFactory>
{
    [Fact]
    public async Task RefreshAndLogout_AboveTheSessionLimit_Return429()
    {
        var client = factory.CreateClient();
        var statuses = new List<HttpStatusCode>();

        foreach (var path in new[] { "/api/v1/auth/refresh", "/api/v1/auth/logout", "/api/v1/auth/refresh" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path);
            request.Headers.Add("X-Requested-With", "XMLHttpRequest");
            statuses.Add((await client.SendAsync(request)).StatusCode);
        }

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.NoContent, HttpStatusCode.TooManyRequests], statuses);
    }
}

public class JwtConfigurationTests
{
    [Fact]
    public void App_RefusesToStart_WhenJwtSigningKeyIsMissing()
    {
        using var factory = new MissingJwtKeyApiFactory();

        var exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("Jwt:SigningKey", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void App_RefusesToStart_WhenJwtSigningKeyIsTooShort()
    {
        using var factory = new WeakJwtKeyApiFactory();

        var exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.DoesNotContain("too-short-key", exception.Message, StringComparison.Ordinal);
    }
}
