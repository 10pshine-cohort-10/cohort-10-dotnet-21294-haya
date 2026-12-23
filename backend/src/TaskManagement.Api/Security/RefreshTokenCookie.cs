namespace TaskManagement.Api.Security;

/// <summary>
/// The refresh token lives only in this cookie:
/// HttpOnly (JavaScript cannot read it, so XSS cannot steal it), Secure (HTTPS only),
/// SameSite=Strict (not sent on cross-site requests) and scoped to the auth endpoints.
/// </summary>
public static class RefreshTokenCookie
{
    /// <summary>The "__Secure-" prefix makes browsers reject the cookie unless it is Secure.</summary>
    public const string Name = "__Secure-refresh_token";

    public const string Path = "/api/v1/auth";

    /// <summary>
    /// Header required on cookie-authenticated endpoints (refresh, logout). Browsers only send custom headers
    /// cross-origin after a CORS preflight, which is limited to the configured frontend origins (CSRF defence).
    /// </summary>
    public const string CsrfHeaderName = "X-Requested-With";

    public const string CsrfHeaderValue = "XMLHttpRequest";

    public static void Append(HttpResponse response, string token, DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Append(Name, token, CreateOptions(expiresAt));
    }

    public static void Delete(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Delete(Name, CreateOptions(expiresAt: null));
    }

    public static string? Read(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Cookies.TryGetValue(Name, out var value) ? value : null;
    }

    public static bool HasCsrfHeader(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return string.Equals(request.Headers[CsrfHeaderName], CsrfHeaderValue, StringComparison.Ordinal);
    }

    private static CookieOptions CreateOptions(DateTimeOffset? expiresAt) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        IsEssential = true,
        Expires = expiresAt,
    };
}
