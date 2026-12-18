// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Threading.RateLimiting;
using Blocwerk.Authentication.Endpoints;
using Blocwerk.Web.Endpoints.Feed;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The per-address limit on the Request Access routes, next to the per-account caps of the service: a person with many accounts
/// from one address is still one address. An IPv6 caller counts per /64 (<see cref="FeedAddress"/>); over the limit is a 429
/// with <c>Retry-After</c>. The address is the real client's only once <c>Blocwerk:Server:TrustedProxies</c> is set.
/// </summary>
public static class AccessRequestRateLimit
{
    /// <summary>The policy's name.</summary>
    public const string Policy = "access-requests";

    /// <summary>Calls one address may make per <see cref="Window"/>.</summary>
    public const int PerWindow = 20;

    /// <summary>The window.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>Registers the policy.</summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddAccessRequestRateLimit(this IServiceCollection services) =>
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
