// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Threading.RateLimiting;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Web.Endpoints.Feed;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// A token bucket per address (an IPv6 caller per /64, <see cref="FeedAddress"/>) on the share-token reads of the wall
/// documents and assets (<c>/docs</c>, <c>/d/</c>, <c>/a/</c>), for callers with no credential: the demo wall's readers
/// and anyone holding a share link. A signed-in person and a device key pass untouched, and so do a kiosk tablet and a
/// visitor (both tied to one wall by their cookie) on that wall, while on any other wall they are counted; the device
/// keys have their own bucket (<see cref="DeviceKeySyncRateLimiter"/>).
/// While the instance runs public walls, a signed-in caller who is not a member of the wall they read is counted too
/// (<see cref="WallMemberMemo"/>): they read a public wall as anybody does.
/// </summary>
/// <remarks>
/// Generous on purpose: the files are named by their hash, so a well-behaved app reads each one once, and a first read
/// of a big wall (one request per panel photo, texture, splat level and document) goes through at once. The bucket
/// holds <see cref="DefaultBurst"/> requests and refills <see cref="DefaultPerSecond"/> a second, which still stops a
/// loop. Beyond it: a bare 429 with <c>Retry-After: 1</c>, like the device keys' bucket.
/// </remarks>
/// <param name="burst">The bucket's size.</param>
/// <param name="perPeriod">The requests it refills per <paramref name="period"/>.</param>
/// <param name="period">The refill period; one second unless a test needs a bucket that does not refill meanwhile.</param>
public sealed class AnonymousReadRateLimiter(
    int burst = AnonymousReadRateLimiter.DefaultBurst,
    int perPeriod = AnonymousReadRateLimiter.DefaultPerSecond,
    TimeSpan? period = null) : IEndpointFilter, IDisposable
{
    public const int DefaultBurst = 2000;

    public const int DefaultPerSecond = 10;

    private readonly WallMemberMemo members = new();

    private readonly PartitionedRateLimiter<string> limiter = PartitionedRateLimiter.Create<string, string>(
        address => RateLimitPartition.GetTokenBucketLimiter(
            address,
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = burst,
                TokensPerPeriod = perPeriod,
                ReplenishmentPeriod = period ?? TimeSpan.FromSeconds(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            }));

    /// <summary>Takes one request from <paramref name="address"/>'s bucket; false when it is empty.</summary>
    public bool TryAcquire(IPAddress? address)
    {
        using var lease = limiter.AttemptAcquire(FeedAddress.PartitionOf(address));
        return lease.IsAcquired;
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (IsOwnWallOfTheSession(http)
            || (http.User.Identity?.IsAuthenticated == true && !await IsStrangerOnAPublicInstanceAsync(http))
            || TryAcquire(http.Connection.RemoteIpAddress))
        {
            return await next(context);
        }

        http.Response.Headers.RetryAfter = "1";
        return Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }

    public void Dispose() => limiter.Dispose();

    // While the instance runs public walls, a signed-in caller who is not one of the wall's people reads it as anybody
    // does (the public class, or a share link, the demo wall's included), so they are counted as anybody is: a share
    // token in a signed-in stranger's request does not lift the count, as it does not for a caller with nothing.
    // With the switch off, and for members on their own walls, nothing changes: no lookup, no count.
    private async Task<bool> IsStrangerOnAPublicInstanceAsync(HttpContext http) =>
        http.RequestServices?.GetService<PublicWallsSwitch>() is { Enabled: true }
        && (!Guid.TryParse(http.Request.RouteValues["wallId"]?.ToString(), out var wallId) || !await members.IsMemberAsync(http, wallId));

    // A kiosk tablet or a visitor-link cookie passes uncounted on the one wall it belongs to, and is counted like
    // anybody on every other wall (and on a route that names none).
    private static bool IsOwnWallOfTheSession(HttpContext http) =>
        KioskViewing.ViewableWallId(http.RequestServices?.GetService<IKioskContext>()) is { } own
        && Guid.TryParse(http.Request.RouteValues["wallId"]?.ToString(), out var wallId)
        && wallId == own;
}
