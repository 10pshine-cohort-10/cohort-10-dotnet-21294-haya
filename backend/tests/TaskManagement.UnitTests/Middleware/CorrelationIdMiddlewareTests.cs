using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using TaskManagement.Api.Middleware;

namespace TaskManagement.UnitTests.Middleware;

public class CorrelationIdMiddlewareTests
{
    [Theory]
    [InlineData("abc-123")]
    [InlineData("0f8fad5b.d9cb_469f")]
    public void ResolveCorrelationId_ReusesValidIncomingValue(string incoming)
    {
        var result = CorrelationIdMiddleware.ResolveCorrelationId(new StringValues(incoming));

        Assert.Equal(incoming, result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("bad value with spaces")]
    [InlineData("line1\r\nFake-Log-Entry: injected")]
    [InlineData("abc\n")]
    [InlineData("<script>alert(1)</script>")]
    public void ResolveCorrelationId_ReplacesUnsafeValue(string incoming)
    {
        var result = CorrelationIdMiddleware.ResolveCorrelationId(new StringValues(incoming));

        Assert.NotEqual(incoming, result);
        Assert.True(Guid.TryParseExact(result, "N", out _));
    }

    [Fact]
    public void ResolveCorrelationId_ReplacesTooLongValue()
    {
        var tooLong = new string('a', 65);

        var result = CorrelationIdMiddleware.ResolveCorrelationId(new StringValues(tooLong));

        Assert.NotEqual(tooLong, result);
    }

    [Fact]
    public void ResolveCorrelationId_ReplacesMultipleHeaderValues()
    {
        var result = CorrelationIdMiddleware.ResolveCorrelationId(new StringValues(["first", "second"]));

        Assert.NotEqual("first", result);
        Assert.NotEqual("second", result);
    }

    [Fact]
    public void ResolveCorrelationId_CreatesNewValue_WhenHeaderMissing()
    {
        var result = CorrelationIdMiddleware.ResolveCorrelationId(StringValues.Empty);

        Assert.True(Guid.TryParseExact(result, "N", out _));
    }

    [Fact]
    public async Task InvokeAsync_StoresCorrelationIdForRequestAndCallsNext()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = "request-42";
        var nextCalled = false;
        var middleware = new CorrelationIdMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.True(nextCalled);
        Assert.Equal("request-42", context.Items[CorrelationIdMiddleware.ItemKey]);
    }
}
