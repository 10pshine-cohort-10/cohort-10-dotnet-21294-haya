using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TaskManagement.Api.ErrorHandling;

namespace TaskManagement.UnitTests.ErrorHandling;

public sealed class GlobalExceptionHandlerTests : IDisposable
{
    private const string SensitiveMessage = "Connection string Server=db;Password=secret";

    private readonly ServiceProvider _services;
    private readonly GlobalExceptionHandler _handler;

    public GlobalExceptionHandlerTests()
    {
        _services = new ServiceCollection()
            .AddLogging()
            .AddProblemDetails()
            .BuildServiceProvider();

        _handler = new GlobalExceptionHandler(
            _services.GetRequiredService<IProblemDetailsService>(),
            NullLogger<GlobalExceptionHandler>.Instance);
    }

    [Fact]
    public async Task TryHandleAsync_ReturnsGenericProblemDetails_WithoutExceptionDetails()
    {
        var context = CreateContext();

        var handled = await _handler.TryHandleAsync(
            context, new InvalidOperationException(SensitiveMessage), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType, StringComparison.Ordinal);

        var body = await ReadBodyAsync(context);
        Assert.DoesNotContain("secret", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(nameof(InvalidOperationException), body, StringComparison.Ordinal);

        using var json = JsonDocument.Parse(body);
        Assert.Equal(500, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(
            "An unexpected error occurred. Please try again later.",
            json.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task TryHandleAsync_UsesStatusCodeOfBadHttpRequestException()
    {
        var context = CreateContext();

        await _handler.TryHandleAsync(
            context,
            new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge),
            CancellationToken.None);

        Assert.Equal(StatusCodes.Status413PayloadTooLarge, context.Response.StatusCode);
    }

    [Fact]
    public async Task TryHandleAsync_TreatsClientCancellationAsHandledWithoutBody()
    {
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var context = CreateContext();
        context.RequestAborted = aborted.Token;

        var handled = await _handler.TryHandleAsync(
            context, new OperationCanceledException(aborted.Token), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(GlobalExceptionHandler.ClientClosedRequest, context.Response.StatusCode);
        Assert.Equal(0, context.Response.Body.Length);
    }

    [Fact]
    public void Map_ReturnsInternalServerError_ForUnknownExceptions()
    {
        var (statusCode, title) = GlobalExceptionHandler.Map(new ArgumentException(SensitiveMessage));

        Assert.Equal(StatusCodes.Status500InternalServerError, statusCode);
        Assert.DoesNotContain("secret", title, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose() => _services.Dispose();

    private DefaultHttpContext CreateContext() => new()
    {
        RequestServices = _services,
        Response = { Body = new MemoryStream() },
    };

    private static async Task<string> ReadBodyAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        return await reader.ReadToEndAsync();
    }
}
