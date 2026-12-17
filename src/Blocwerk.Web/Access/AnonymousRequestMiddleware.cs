// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;

namespace Blocwerk.Web.Access;

/// <summary>
/// Marks an anonymous read of a wall's data (<see cref="AnonymousRequestMark"/>), so every context made for it refuses a
/// save (<see cref="GuestWriteInterceptor"/>): on such a request "no user" is a stranger, not background work. It marks only
/// a GET or HEAD under <c>/api/walls/</c> from nobody signed in and no kiosk tablet or visitor; sign-in, pairing, device
/// registration and every other route that writes without a user are never marked.
/// </summary>
public sealed class AnonymousRequestMiddleware(RequestDelegate next)
{
    private static readonly PathString WallApi = new("/api/walls");

    /// <summary>Marks the request when it is an anonymous wall read, then runs the rest of the pipeline.</summary>
    /// <param name="context">The request.</param>
    /// <param name="mark">The request's mark.</param>
    /// <param name="kiosk">Tells a tablet or a visitor from a stranger.</param>
    /// <returns>A task that completes with the request.</returns>
    public async Task InvokeAsync(HttpContext context, AnonymousRequestMark mark, IKioskContext kiosk)
    {
        if (IsAnonymousWallRead(context))
        {
            await kiosk.InitializeAsync();
            if (!kiosk.IsKiosk && kiosk.VisitorExpiresAt is null)
            {
                mark.Mark();
            }
        }

        await next(context);
    }

    private static bool IsAnonymousWallRead(HttpContext context) =>
        context.User.Identity?.IsAuthenticated != true
        && (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
        && context.Request.Path.StartsWithSegments(WallApi);
}
