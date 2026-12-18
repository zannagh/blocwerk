// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Threading.RateLimiting;
using Blocwerk.Authentication.Endpoints;
using Blocwerk.Web.Endpoints.Feed;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The limit on <c>GET /api/v1/public-walls</c>, the one index anyone may read: per address (an IPv6 caller per /64,
/// <see cref="FeedAddress"/>), <see cref="PerWindow"/> requests a minute as for the demo wall, then 429 with
/// <c>Retry-After</c>. The address is the real client's only once <c>Blocwerk:Server:TrustedProxies</c> is set, which the
/// instance switch for public walls insists on.
/// </summary>
public static class PublicWallListRateLimit
{
    /// <summary>The policy's name.</summary>
    public const string Policy = "public-walls";

    /// <summary>Requests one address may make per <see cref="Window"/>.</summary>
    public const int PerWindow = 30;

    /// <summary>The window.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>Registers the policy.</summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddPublicWallListRateLimit(this IServiceCollection services) =>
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
