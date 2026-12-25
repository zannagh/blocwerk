// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The wall's border for the companion app: one polygon per wall, drawn over the live centre panel's photo, saved through
/// <see cref="IWallService.SetBorderPointsAsync"/> as the web's wall settings do.
/// </summary>
/// <remarks>
/// A linked device key only, never cached. Members read it, admins (the owner included) change it: anyone who is not a
/// member (and an unknown wall) gets a bare 404, a member or moderator who saves 403 <c>{ message }</c>.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/border")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[IgnoreAntiforgeryToken]
[Produces("application/json")]
public sealed class DeviceWallBorderController(
    IWallService walls,
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ApiWriteAudit audit) : ControllerBase
{
    /// <summary>The fewest corners of a border.</summary>
    public const int MinPoints = 3;

    /// <summary>The most corners of a border.</summary>
    public const int MaxPoints = 200;

    /// <summary>The refusal for points that are no border.</summary>
    public const string PointsShape = "Send points: none to remove the border, or 3 to 200 of { dx, dy }, each from 0 to 1.";

    /// <summary>The change journal action of saving the border.</summary>
    public const string SaveAction = "wall-border.set";

    /// <summary>The wall's border.</summary>
    [HttpGet]
    [DeviceKeySyncRateLimit]
    [ProducesResponseType<DeviceBorderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid wallId, CancellationToken ct)
    {
        var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        return caller is { IsMember: true } ? Ok(await ReadAsync(wallId, caller, ct)) : NotFound();
    }

    /// <summary>Replaces the wall's border; empty <c>points</c> removes it. Admins only.</summary>
    [HttpPut]
    [DeviceKeyWriteRateLimit]
    [ProducesResponseType<DeviceBorderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Put(Guid wallId, [FromBody] DeviceBorderRequest? body, CancellationToken ct)
    {
        var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        if (DeviceWallRefusal.UnlessAdmin(caller) is { } refused)
        {
            return refused;
        }

        if (body?.Points is not { } points || !IsBorder(points))
        {
            return BadRequest(new ApiErrorResponse(PointsShape));
        }

        return await audit.RunAsync(User, wallId, SaveAction, async () =>
        {
            try
            {
                await walls.SetBorderPointsAsync(wallId, [.. points.OfType<ShapePoint>()]);
                return Ok(await ReadAsync(wallId, caller!, ct));
            }
            catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } answer)
            {
                return answer;
            }
        });
    }

    private static bool IsBorder(List<ShapePoint?> points) =>
        points.Count == 0
        || (points.Count is >= MinPoints and <= MaxPoints && points.All(p => p is not null && InPhoto(p.Dx) && InPhoto(p.Dy)));

    // False for NaN and the infinities too.
    private static bool InPhoto(double value) => value is >= 0 and <= 1;

    private async Task<DeviceBorderResponse> ReadAsync(Guid wallId, WallCaller caller, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = caller.UserId;
        var border = await db.Walls.AsNoTracking().Where(w => w.Id == wallId).Select(w => w.BorderPoints).FirstOrDefaultAsync(ct);

        // The photo the web draws the border on: the newest one of the centre panel.
        var panelId = await db.WallPanels.AsNoTracking()
            .Where(p => p.WallId == wallId && p.Col == 0 && p.Row == 0 && p.Photo != null)
            .OrderByDescending(p => p.Generation)
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync(ct);
        return new DeviceBorderResponse(panelId, [.. (border ?? []).Select(p => new DocumentPoint(p.Dx, p.Dy))], caller.IsAdmin);
    }
}
