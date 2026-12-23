using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TaskManagement.Api.Middleware;
using TaskManagement.IntegrationTests.Infrastructure;

namespace TaskManagement.IntegrationTests;

public class ApiFoundationTests(TestApiFactory factory) : IClassFixture<TestApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private readonly HttpClient _authenticatedClient = factory.CreateAuthenticatedClient();

    [Fact]
    public async Task Health_IsAvailableAnonymously()
    {
        var response = await _client.GetAsync(new Uri("/health", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/test/ping")]
    [InlineData("/does-not-exist")]
    public async Task Responses_IncludeSecurityHeaders(string path)
    {
        var response = await _client.GetAsync(new Uri(path, UriKind.Relative));

        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
        Assert.Equal("no-referrer", Header(response, "Referrer-Policy"));
        Assert.Contains("default-src 'none'", Header(response, "Content-Security-Policy"), StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", Header(response, "Content-Security-Policy"), StringComparison.Ordinal);
        Assert.NotNull(Header(response, "Permissions-Policy"));
        Assert.False(response.Headers.Contains("Server"));
    }

    [Fact]
    public async Task CorrelationId_IsEchoed_WhenValid()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add(CorrelationIdMiddleware.HeaderName, "client-req-1");

        var response = await _client.SendAsync(request);

        Assert.Equal("client-req-1", Header(response, CorrelationIdMiddleware.HeaderName));
    }

    [Fact]
    public async Task CorrelationId_IsReplaced_WhenUnsafe()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.TryAddWithoutValidation(CorrelationIdMiddleware.HeaderName, "<script>x</script>");

        var response = await _client.SendAsync(request);

        var returned = Header(response, CorrelationIdMiddleware.HeaderName);
        Assert.NotNull(returned);
        Assert.NotEqual("<script>x</script>", returned);
    }

    [Fact]
    public async Task UnhandledException_ReturnsProblemDetails_WithoutInternalDetails()
    {
        var response = await _client.GetAsync(new Uri("/test/throw", UriKind.Relative));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("super-secret", body, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
        Assert.DoesNotContain(" at ", body, StringComparison.Ordinal);

        using var json = JsonDocument.Parse(body);
        Assert.True(json.RootElement.TryGetProperty("traceId", out _));
        Assert.Equal(
            Header(response, CorrelationIdMiddleware.HeaderName),
            json.RootElement.GetProperty("correlationId").GetString());
    }

    [Theory]
    [InlineData("/test/throw", HttpStatusCode.InternalServerError)]
    [InlineData("/does-not-exist", HttpStatusCode.NotFound)]
    public async Task Errors_ReturnProblemDetails_EvenWhenClientDoesNotAcceptJson(string path, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Accept.ParseAdd("application/xml");

        var response = await _authenticatedClient.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(body);
        Assert.Equal((int)expected, json.RootElement.GetProperty("status").GetInt32());
        Assert.True(json.RootElement.TryGetProperty("traceId", out _));
        Assert.True(json.RootElement.TryGetProperty("correlationId", out _));
        Assert.DoesNotContain("super-secret", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownRoute_ReturnsNotFoundProblemDetails_ForAuthenticatedUser()
    {
        var response = await _authenticatedClient.GetAsync(new Uri("/does-not-exist", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task UnknownRoute_ReturnsUnauthorized_ForAnonymousUser()
    {
        // Secure by default (fallback policy): anonymous callers cannot even discover which routes exist.
        var response = await _client.GetAsync(new Uri("/does-not-exist", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger/index.html")]
    public async Task OpenApiAndSwagger_AreNotExposedOutsideDevelopment(string path)
    {
        var anonymous = await _client.GetAsync(new Uri(path, UriKind.Relative));
        var authenticated = await _authenticatedClient.GetAsync(new Uri(path, UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, authenticated.StatusCode);
    }

    [Fact]
    public async Task Cors_AllowsConfiguredOrigin()
    {
        using var request = Preflight(TestApiFactory.AllowedOrigin);

        var response = await _client.SendAsync(request);

        Assert.Equal(TestApiFactory.AllowedOrigin, Header(response, "Access-Control-Allow-Origin"));
        Assert.Equal("true", Header(response, "Access-Control-Allow-Credentials"));
    }

    [Fact]
    public async Task Cors_RejectsUnknownOrigin()
    {
        using var request = Preflight("https://evil.example");

        var response = await _client.SendAsync(request);

        Assert.Null(Header(response, "Access-Control-Allow-Origin"));
    }

    private static HttpRequestMessage Preflight(string origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, "/test/ping");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        return request;
    }

    private static string? Header(HttpResponseMessage response, string name)
    {
        if (response.Headers.TryGetValues(name, out var values))
        {
            return string.Join(",", values);
        }

        return response.Content.Headers.TryGetValues(name, out var contentValues)
            ? string.Join(",", contentValues)
            : null;
    }
}

public class RateLimitingTests(LowRateLimitApiFactory factory) : IClassFixture<LowRateLimitApiFactory>
{
    [Fact]
    public async Task RequestsAboveTheLimit_Return429ProblemDetails()
    {
        var client = factory.CreateClient();

        await client.GetAsync(new Uri("/test/ping", UriKind.Relative));
        await client.GetAsync(new Uri("/test/ping", UriKind.Relative));
        var response = await client.GetAsync(new Uri("/test/ping", UriKind.Relative));

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.NotNull(response.Headers.RetryAfter);
    }

    [Fact]
    public async Task Health_IsNotRateLimited()
    {
        var client = factory.CreateClient();

        for (var i = 0; i < 5; i++)
        {
            var response = await client.GetAsync(new Uri("/health", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }
}

public class StartupValidationTests
{
    [Fact]
    public void App_RefusesToStart_WhenNoCorsOriginIsConfigured()
    {
        using var factory = new MissingCorsApiFactory();

        var exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("CORS origin", exception.Message, StringComparison.Ordinal);
    }
}
