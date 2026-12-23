using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TaskManagement.Api.Extensions;
using TaskManagement.Api.Options;

namespace TaskManagement.UnitTests.Options;

public class ReverseProxySettingsTests
{
    [Fact]
    public void Validate_AcceptsAddressesAndNetworks()
    {
        var settings = new ReverseProxySettings { KnownProxies = ["172.28.0.10", "::1"], KnownNetworks = ["10.0.0.0/8"] };

        Assert.Empty(Validate(settings));
        Assert.True(settings.IsEnabled);
    }

    [Fact]
    public void IsDisabled_ByDefault() => Assert.False(new ReverseProxySettings().IsEnabled);

    [Theory]
    [InlineData("not-an-ip", null)]
    [InlineData(null, "10.0.0.0/33")]
    [InlineData(null, "0.0.0.0/0")]
    [InlineData(null, "::/0")]
    public void Validate_RejectsInvalidOrTrustEverythingValues(string? proxy, string? network)
    {
        var settings = new ReverseProxySettings
        {
            KnownProxies = proxy is null ? [] : [proxy],
            KnownNetworks = network is null ? [] : [network],
        };

        Assert.NotEmpty(Validate(settings));
    }

    [Fact]
    public async Task ForwardedFor_IsApplied_OnlyForTheConfiguredProxy()
    {
        var options = BuildOptions(("ReverseProxy:KnownProxies:0", "172.28.0.10"));

        var fromProxy = await RunAsync(options, remoteIp: "172.28.0.10", forwardedFor: "203.0.113.7");
        var fromClient = await RunAsync(options, remoteIp: "198.51.100.20", forwardedFor: "203.0.113.7");

        Assert.Equal(IPAddress.Parse("203.0.113.7"), fromProxy);
        Assert.Equal(IPAddress.Parse("198.51.100.20"), fromClient);
    }

    [Fact]
    public async Task ForwardedFor_UsesOnlyTheProxysOwnEntry_SoClientsCannotPrependFakeAddresses()
    {
        var options = BuildOptions(("ReverseProxy:KnownNetworks:0", "172.28.0.0/24"));

        var remote = await RunAsync(options, remoteIp: "172.28.0.10", forwardedFor: "1.2.3.4, 203.0.113.7");

        Assert.Equal(IPAddress.Parse("203.0.113.7"), remote);
    }

    [Fact]
    public async Task EmptyProxyLists_WouldTrustEveryone_SoThePipelineMustSkipTheMiddleware()
    {
        // Documents why UseApiPipeline only adds UseForwardedHeaders when a proxy is configured:
        // with both lists empty, ASP.NET Core accepts forwarded headers from any sender.
        var options = BuildOptions();

        var remote = await RunAsync(options, remoteIp: "198.51.100.20", forwardedFor: "203.0.113.7");

        Assert.Equal(IPAddress.Parse("203.0.113.7"), remote);
        Assert.False(new ReverseProxySettings().IsEnabled);
    }

    private static List<ValidationResult> Validate(ReverseProxySettings settings)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(settings, new ValidationContext(settings), results, validateAllProperties: true);
        return results;
    }

    private static IOptions<ForwardedHeadersOptions> BuildOptions(params (string Key, string Value)[] values)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddApiForwardedHeaders()
            .BuildServiceProvider();
        return services.GetRequiredService<IOptions<ForwardedHeadersOptions>>();
    }

    private static async Task<IPAddress?> RunAsync(IOptions<ForwardedHeadersOptions> options, string remoteIp, string forwardedFor)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remoteIp);
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        var middleware = new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, options);

        await middleware.Invoke(context);

        return context.Connection.RemoteIpAddress;
    }
}
