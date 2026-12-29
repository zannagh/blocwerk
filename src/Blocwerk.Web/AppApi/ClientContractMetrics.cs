// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics.Metrics;
using Blocwerk.Core.Telemetry;

namespace Blocwerk.Web.AppApi;

/// <summary>
/// Which contract versions call the API, so it can be seen when the oldest one is gone. The tags take few values
/// whatever a client sends: a version outside what is served is only <c>older</c> or <c>newer</c>, and one of an earlier
/// major only its major. The app released before the header counts as <c>ios-unversioned</c>, told by its user agent
/// (a count only, nothing depends on it).
/// </summary>
public static class ClientContractMetrics
{
    private static readonly Counter<long> Requests = Otel.Meter.CreateCounter<long>(
        "blocwerk.api.client.requests", unit: "{request}",
        description: "API requests by the client's platform and contract version.");

    /// <summary>Whether this user agent is the iOS app's: URLSession's, under the app's name.</summary>
    public static bool IsAppUserAgent(string userAgent) =>
        userAgent.StartsWith("Blocwerk/", StringComparison.Ordinal) && userAgent.Contains(" CFNetwork/", StringComparison.Ordinal);

    public static void Record(string header, string userAgent)
    {
        var (platform, contract) = Tags(header, userAgent);
        Requests.Add(1, new KeyValuePair<string, object?>("platform", platform), new KeyValuePair<string, object?>("contract", contract));
    }

    internal static (string Platform, string Contract) Tags(string header, string userAgent)
    {
        if (header.Length == 0 && IsAppUserAgent(userAgent))
        {
            return ("ios-unversioned", "none");
        }

        if (ClientContract.Parse(header) is not { } client)
        {
            return (header switch { "" => "none", "1" => "web", _ => "other" }, "none");
        }

        var platform = client.Platform is "ios" or "android" ? client.Platform : "other";
        var current = System.Version.Parse(AppApiContract.Version);
        if (client.IsOlderThan(System.Version.Parse(AppApiContract.OldestServed)))
        {
            return (platform, "older");
        }

        var newer = (client.Contract.Major, client.Contract.Minor).CompareTo((current.Major, current.Minor)) > 0;
        if (newer)
        {
            return (platform, "newer");
        }

        var minor = client.Contract.Major == current.Major ? $"{client.Contract.Minor}" : "x";
        return (platform, $"{client.Contract.Major}.{minor}");
    }
}
