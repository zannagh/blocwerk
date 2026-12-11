// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// How an app with no account finds the instance's demo wall: its id, name and share token, so it reads the wall on the
/// share-token routes as any share link is read. The wall is the one <c>BLOCWERK__DEMOWALLID</c> names, and only while
/// it is marked as a demo wall and has no member, so neither a wrong id nor a demo flag set on a wall people use ever
/// hands out a real wall's token. 404 when there is no demo.
/// </summary>
/// <remarks>
/// <c>[Authorize]</c> with <c>[AllowAnonymous]</c>, as the visitor routes: the route declares its authorization and admits
/// everybody, since the caller has no credential. A GET only, limited per address (<see cref="DemoRateLimit"/>), never
/// cached, and it answers the same to every caller.
/// </remarks>
[ApiController]
[Route("api/v1/demo")]
[Authorize]
[AllowAnonymous]
[EnableRateLimiting(DemoRateLimit.Policy)]
[Produces("application/json")]
public sealed class DemoController(IDbContextFactory<BlocwerkDbContext> contexts, BlocwerkSettings settings) : ControllerBase
{
    /// <summary>The demo wall, or 404 when this server has none.</summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The demo wall's id, name, read token and last change.</returns>
    [HttpGet]
    [ProducesResponseType<DemoWallResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (settings.DemoWallId is not { } wallId)
        {
            return NotFound();
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.Id == wallId && w.IsDemo && w.ShareToken != null && !w.Members.Any())
            .Select(w => new { w.Id, w.Name, w.ShareToken, w.CreatedAt })
            .FirstOrDefaultAsync(ct);
        if (wall is null)
        {
            return NotFound();
        }

        var changed = await db.WallChanges.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.WallId == wallId)
            .OrderByDescending(c => c.Seq)
            .Select(c => (DateTimeOffset?)c.CreatedAt)
            .FirstOrDefaultAsync(ct);
        return Ok(new DemoWallResponse(wall.Id, wall.Name, wall.ShareToken!, changed ?? wall.CreatedAt));
    }
}
