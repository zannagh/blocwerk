// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics.Metrics;
using Blocwerk.Core.Telemetry;

namespace Blocwerk.Web.AppApi;

/// <summary>
/// Which contract versions call the API, so it can be seen when the oldest one is gone. The tags take few values
/// whatever a client sends: a version outside what is served is only <c>older</c> or <c>newer</c>.
/// </summary>
public static class ClientContractMetrics
{
    private static readonly Counter<long> Requests = Otel.Meter.CreateCounter<long>(
        "blocwerk.api.client.requests", unit: "{request}",
        description: "API requests by the client's platform and contract version.");

    public static void Record(string header)
    {
        var (platform, contract) = Tags(header);
        Requests.Add(1, new KeyValuePair<string, object?>("platform", platform), new KeyValuePair<string, object?>("contract", contract));
    }

    internal static (string Platform, string Contract) Tags(string header)
    {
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
        return (platform, newer ? "newer" : $"{client.Contract.Major}.{client.Contract.Minor}");
    }
}
