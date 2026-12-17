using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Blocwerk.Web;

/// <summary>
/// Applies <c>Blocwerk:Server:TrustedProxies</c> to the forwarded-headers middleware.
/// </summary>
/// <remarks>
/// Empty keeps the historical behaviour — both trust lists cleared, so ANY sender's
/// <c>X-Forwarded-For</c> is believed — which is safe only while the app is reachable solely through
/// the reverse proxy. Listing the proxy makes the client IP (and with it the per-IP rate limit on the
/// API-key login, and every log line) trustworthy even if the port is ever exposed directly. With entries, the
/// whole chain is walked, so a client behind several listed proxies is still found.
/// </remarks>
public static class TrustedProxies
{
    public static void Apply(ForwardedHeadersOptions options, IReadOnlyList<string> entries)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();

        if (entries.Count > 0)
        {
            // Walk the chain from the right through every listed proxy; the first address that is not one of them is
            // the client. The default limit of one stops at the nearest hop, which behind two proxies is the first
            // proxy and not the client. A header from a sender that is not listed is ignored whatever it says.
            options.ForwardLimit = null;
        }

        foreach (var entry in entries)
        {
            if (entry.Contains('/', StringComparison.Ordinal))
            {
                options.KnownIPNetworks.Add(ParseNetwork(entry));
            }
            else
            {
                options.KnownProxies.Add(ParseAddress(entry));
            }
        }
    }

    /// <summary>True when no proxy is listed, so any sender's <c>X-Forwarded-For</c> is believed.</summary>
    /// <param name="entries">The configured entries.</param>
    /// <returns>Whether the list is empty.</returns>
    public static bool IsOpen(IReadOnlyList<string> entries) => entries.Count == 0;

    /// <summary>
    /// Refuses to start a public-facing instance that believes every sender's forwarded address, because every
    /// per-address limit can then be dodged with a forged header. Not called by anything yet: the instance switch for
    /// public walls calls it, so an instance without the switch starts as before.
    /// </summary>
    /// <param name="entries">The configured entries.</param>
    /// <param name="publicFacing">Whether the instance serves anonymous readers.</param>
    /// <param name="allowUntrusted">The explicit opt-out for an instance that is reachable only through its proxy.</param>
    public static void EnsureSet(IReadOnlyList<string> entries, bool publicFacing, bool allowUntrusted)
    {
        if (publicFacing && IsOpen(entries) && !allowUntrusted)
        {
            throw new InvalidOperationException(
                "Blocwerk:Server:TrustedProxies is empty, so any sender's X-Forwarded-For is believed and per-address limits can be dodged. "
                + "List the reverse proxy's address or network, or set BLOCWERK__PUBLICWALLS__ALLOWUNTRUSTEDPROXY=true if the app is reachable only through it.");
        }
    }

    // A bad entry fails startup: silently dropping it would leave the proxy untrusted and every
    // client looking like it came from the proxy's address.
    private static System.Net.IPNetwork ParseNetwork(string entry) =>
        System.Net.IPNetwork.TryParse(entry, out var network)
            ? network
            : throw new InvalidOperationException($"Blocwerk:Server:TrustedProxies: '{entry}' is not a CIDR network.");

    private static IPAddress ParseAddress(string entry) =>
        IPAddress.TryParse(entry, out var address)
            ? address
            : throw new InvalidOperationException($"Blocwerk:Server:TrustedProxies: '{entry}' is not an IP address.");
}
