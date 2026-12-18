// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Public;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The list of public walls, for anyone: no account and no key. It is discovery only, like <c>GET /api/v1/demo</c>; a wall
/// on it is then read through <c>/api/walls/{w}/…</c> with no credential. It is never part of <c>/api/v1/me/walls</c>.
/// </summary>
/// <remarks>
/// Each wall is its id, its name and its cover photo's sha: nothing about people. 404 (<c>no-store</c>) while the instance
/// switch for public walls is off; otherwise <c>public, max-age=300</c>, the same for every caller. Limited per address
/// (<see cref="PublicWallListRateLimit"/>), paged with a cap on the page size and on the pages served.
/// </remarks>
[ApiController]
[Route("api/v1/public-walls")]
[Authorize]
[AllowAnonymous]
[EnableRateLimiting(PublicWallListRateLimit.Policy)]
[Produces("application/json")]
public sealed class PublicWallsController(PublicWallList list, PublicWallsSwitch publicWalls) : ControllerBase
{
    /// <summary>What a shared cache may keep the list for.</summary>
    public const string CacheControl = "public, max-age=300";

    /// <summary>One page of the public walls, by name; 404 when this server has public walls switched off.</summary>
    /// <param name="page">The zero-based page (0 to 19).</param>
    /// <param name="limit">The page size (1 to 50, 20 when left out).</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The walls of the page and the next page, if any.</returns>
    [HttpGet]
    [ProducesResponseType<PublicWallListPage>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get([FromQuery] int page = 0, [FromQuery] int limit = PublicWallList.DefaultPageSize, CancellationToken ct = default)
    {
        if (!publicWalls.Enabled)
        {
            Response.Headers.CacheControl = "no-store";
            return NotFound();
        }

        var walls = await list.PageAsync(page, limit, ct);
        Response.Headers.CacheControl = CacheControl;
        return Ok(walls);
    }
}
