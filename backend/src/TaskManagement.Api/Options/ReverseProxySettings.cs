using System.ComponentModel.DataAnnotations;
using System.Net;

namespace TaskManagement.Api.Options;

/// <summary>
/// Reverse proxies (e.g. the nginx container that serves the frontend) whose X-Forwarded-For / X-Forwarded-Proto
/// headers are trusted. Bound from the "ReverseProxy" section. Empty by default: then no forwarded header is
/// trusted, because any client could send one to fake its IP address and bypass the per-IP rate limits.
/// </summary>
public sealed class ReverseProxySettings : IValidatableObject
{
    public const string SectionName = "ReverseProxy";

    /// <summary>Exact proxy addresses, e.g. "172.28.0.10".</summary>
    public IReadOnlyList<string> KnownProxies { get; init; } = [];

    /// <summary>Proxy networks in CIDR notation, e.g. "172.28.0.0/24".</summary>
    public IReadOnlyList<string> KnownNetworks { get; init; } = [];

    public bool IsEnabled => KnownProxies.Count > 0 || KnownNetworks.Count > 0;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var proxy in KnownProxies ?? [])
        {
            if (!IPAddress.TryParse(proxy, out _))
            {
                yield return new ValidationResult($"'{proxy}' is not a valid IP address.", [nameof(KnownProxies)]);
            }
        }

        foreach (var network in KnownNetworks ?? [])
        {
            if (!IPNetwork.TryParse(network, out var parsed))
            {
                yield return new ValidationResult($"'{network}' is not a valid CIDR network.", [nameof(KnownNetworks)]);
            }
            else if (parsed.PrefixLength == 0)
            {
                // 0.0.0.0/0 would trust every client, which defeats the purpose.
                yield return new ValidationResult($"'{network}' would trust every address.", [nameof(KnownNetworks)]);
            }
        }
    }
}
