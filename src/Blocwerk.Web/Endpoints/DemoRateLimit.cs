// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Threading.RateLimiting;
using Blocwerk.Authentication.Endpoints;
using Blocwerk.Web.Endpoints.Feed;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The per-address limit of <c>GET /api/v1/demo</c> (an IPv6 caller per /64, <see cref="FeedAddress"/>): an app asks
/// once on start and on a pull to refresh, so <see cref="PerWindow"/> a minute leaves a gym's phones behind one NAT
/// plenty and stops a loop. Beyond it: 429 with <c>Retry-After</c>.
/// </summary>
public static class DemoRateLimit
{
    public const string Policy = "demo";

    /// <summary>Requests one address may make per <see cref="Window"/>.</summary>
    public const int PerWindow = 30;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddDemoRateLimit(this IServiceCollection services) =>
        services.AddRateLimitPolicy(
            Policy,
            http => RateLimitPartition.GetFixedWindowLimiter(
                FeedAddress.PartitionOf(http.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = PerWindow,
                    Window = Window,
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }),
            (context, _) =>
            {
                context.HttpContext.Response.Headers.RetryAfter =
                    ((int)Window.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            });
}
