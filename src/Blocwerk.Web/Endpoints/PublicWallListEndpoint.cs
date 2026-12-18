// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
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
/// caller and is served <c>public, max-age=300</c>, so it must carry nothing of the caller: any <c>Set-Cookie</c> (a
/// session cookie being renewed on this request) is taken off it. Limited per address
/// (<see cref="PublicWallListRateLimit"/>), paged with a cap on the page size and on the pages served.
/// </para>
/// </remarks>
public static class PublicWallListEndpoint
{
    /// <summary>The route.</summary>
    public const string Route = "/api/v1/public-walls";

    /// <summary>What a shared cache may keep the list for.</summary>
    public const string CacheControl = "public, max-age=300";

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

    internal static async Task<IResult> ListAsync(
        HttpContext http,
        [FromServices] PublicWallList list,
        [FromQuery, Range(0, PublicWallList.MaxPage)] int? page,
        [FromQuery, Range(1, PublicWallList.MaxPageSize)] int? limit,
        CancellationToken ct)
    {
        var walls = await list.PageAsync(page ?? 0, limit ?? PublicWallList.DefaultPageSize, ct);
        http.Response.Headers.CacheControl = CacheControl;
        http.Response.OnStarting(() =>
        {
            http.Response.Headers.Remove(HeaderNames.SetCookie);
            return Task.CompletedTask;
        });
        return Results.Ok(walls);
    }
}
