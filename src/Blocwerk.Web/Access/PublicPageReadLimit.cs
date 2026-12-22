// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Web.Access;

/// <summary>
/// Counts a load of a static page for a visitor of a public wall (<c>/public/walls/…</c>, <c>/public/gyms/…</c>) per address, in its own bucket
/// (<see cref="PublicPageBucket"/>): a boulder page costs several queries, so an empty bucket answers 429 with
/// <c>Retry-After</c> before any of them. A kiosk tablet or a visit-link session is not
/// counted (it is never sent here).
/// </summary>
public sealed class PublicPageReadLimit(RequestDelegate next)
{
    private static readonly PathString PublicPages = new("/public/walls");
    private static readonly PathString PublicGyms = new("/public/gyms");

    /// <summary>Counts the request when it loads a public page, then runs the rest of the pipeline.</summary>
    /// <param name="context">The request.</param>
    /// <param name="limiter">The per-address bucket.</param>
    /// <returns>A task that completes with the request.</returns>
    public async Task InvokeAsync(HttpContext context, PublicPageBucket limiter)
    {
        if ((context.Request.Path.StartsWithSegments(PublicPages) || context.Request.Path.StartsWithSegments(PublicGyms))
            && KioskViewing.ViewableWallId(context.RequestServices.GetService<IKioskContext>()) is null
            && !limiter.TryAcquire(context.Connection.RemoteIpAddress))
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.RetryAfter = PublicPageBucket.RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            return;
        }

        await next(context);
    }
}
