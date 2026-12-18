// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Public;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// <c>GET /api/v1/public-walls</c>: the list of public walls, for anyone, with no account and no key. It is discovery
/// only, like <c>GET /api/v1/demo</c>; a wall on it is then read through <c>/api/walls/{w}/…</c> with no credential. It is
/// never part of <c>/api/v1/me/walls</c>.
/// </summary>
/// <remarks>
/// <para>
/// Mapped only while the instance switch for public walls is on (it is read once, at start-up): with it off there is no
/// such route, so the answer is exactly that of any unknown path, and the OpenAPI document, which is generated from an
/// instance with the default settings, does not list it.
/// </para>
/// <para>
/// Each wall is its id, its name and its cover photo's sha: nothing about people. The answer is the same for every
/// caller and is served <c>public, no-cache</c> (nothing but the immutable assets sends a max-age, so a wall made
/// private leaves every copy of the list at once), so it must carry nothing of the caller: any <c>Set-Cookie</c> (a
/// session cookie being renewed on this request) is taken off it (<see cref="UsePublicWallListWithoutCookies"/>). Limited per address
/// (<see cref="PublicWallListRateLimit"/>), paged with a cap on the page size and on the pages served.
/// </para>
/// </remarks>
public static class PublicWallListEndpoint
{
    /// <summary>The route.</summary>
    public const string Route = "/api/v1/public-walls";

    /// <summary>The list's caching: shared caches may keep it, but must ask again each time (no max-age).</summary>
    public const string CacheControl = "public, no-cache";

    /// <summary>Maps the route, only while <paramref name="publicWalls"/> is on.</summary>
    /// <param name="app">The app.</param>
    /// <param name="publicWalls">The instance switch.</param>
    public static void MapPublicWallList(this WebApplication app, PublicWallsSwitch publicWalls)
    {
        if (!publicWalls.Enabled)
        {
            return;
        }

        app.MapGet(Route, ListAsync)
            .RequireAuthorization()
            .AllowAnonymous()
            .RequireRateLimiting(PublicWallListRateLimit.Policy)
            .Produces<PublicWallListPage>()
            .Produces(StatusCodes.Status429TooManyRequests);
    }

    /// <summary>
    /// Takes every <c>Set-Cookie</c> off the list's response, and on a 200 the cookie handler's no-cache marks with it. It
    /// must be added before authentication: response callbacks run last-registered-first, so this one, registered first,
    /// runs after the cookie handler has appended a renewed session cookie, and nothing of a caller reaches a response
    /// that shared caches keep.
    /// </summary>
    /// <param name="app">The app.</param>
    /// <param name="publicWalls">The instance switch; off, nothing is added.</param>
    public static void UsePublicWallListWithoutCookies(this WebApplication app, PublicWallsSwitch publicWalls)
    {
        if (!publicWalls.Enabled)
        {
            return;
        }

        app.Use((http, next) =>
        {
            // Routing matches the route with a trailing slash too, so the guard does as well.
            if (string.Equals(http.Request.Path.Value?.TrimEnd('/'), Route, StringComparison.OrdinalIgnoreCase))
            {
                http.Response.OnStarting(() =>
                {
                    // The cookie handler that renewed a session also marks the response no-cache; the list's answer is
                    // the same for everyone, so on a 200 its own caching is put back once the cookie is gone.
                    http.Response.Headers.Remove(HeaderNames.SetCookie);
                    if (http.Response.StatusCode == StatusCodes.Status200OK)
                    {
                        http.Response.Headers.Remove(HeaderNames.Pragma);
                        http.Response.Headers.Remove(HeaderNames.Expires);
                        http.Response.Headers.CacheControl = CacheControl;
                    }

                    return Task.CompletedTask;
                });
            }

            return next(http);
        });
    }

    internal static async Task<IResult> ListAsync(
        HttpContext http, [FromServices] PublicWallList list, [FromQuery] int? page, [FromQuery] int? limit, CancellationToken ct)
    {
        // The list clamps both to its bounds: page 0 to MaxPage, limit 1 to MaxPageSize.
        var walls = await list.PageAsync(page ?? 0, limit ?? PublicWallList.DefaultPageSize, ct);
        http.Response.Headers.CacheControl = CacheControl;
        return Results.Ok(walls);
    }
}
