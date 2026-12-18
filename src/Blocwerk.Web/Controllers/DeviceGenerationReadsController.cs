// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The wall as it was, for the companion app's Then / Now switch and "Hold to see original": a boulder's holds at an
/// earlier generation (<see cref="IBoulderService.GetBoulderHoldsAtGenerationAsync"/>) and the wall's panels at that
/// generation (<see cref="IWallPanelService.GetPanelsAsync(Guid, int, CancellationToken)"/>), the two reads the web
/// boulder page draws its "Then" view from. An old panel's photo is read by its sha through <c>/a/{sha}</c>.
/// </summary>
/// <remarks>
/// A linked device key only, counted in the key's sync bucket, never cached. For the wall's members, guests included,
/// as on the web: a wall the caller is not a member of, an unknown boulder, a boulder of another wall and a generation
/// the wall never had all answer the same bare 404.
/// </remarks>
[ApiController]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeySyncRateLimit]
[Produces("application/json")]
public sealed class DeviceGenerationReadsController : ControllerBase
{
    private const string Jpeg = "image/jpeg";

    private readonly IDbContextFactory<BlocwerkDbContext> contexts;
    private readonly ICurrentUserService currentUser;

    public DeviceGenerationReadsController(IDbContextFactory<BlocwerkDbContext> contexts, ICurrentUserService currentUser)
    {
        this.contexts = contexts;
        this.currentUser = currentUser;
    }

    /// <summary>The boulder's holds at an earlier generation: the one named, else the one its "Then" view shows.</summary>
    [HttpGet("api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/then")]
    public async Task<IActionResult> GetBoulderThen(
        Guid wallId,
        Guid boulderId,
        [FromQuery] int? generation,
        [FromServices] IBoulderService boulders,
        CancellationToken ct)
    {
        try
        {
            if (await CurrentGenerationAsync(wallId, ct) is not { } current || !Exists(generation ?? current, current))
            {
                return NotFound();
            }

            var boulder = await boulders.GetBoulderAsync(boulderId);
            if (boulder is null || boulder.WallId != wallId)
            {
                return NotFound();
            }

            if ((generation ?? await boulders.GetHistoricGenerationAsync(boulderId, ct: ct)) is not { } shown)
            {
                return Ok(new DeviceBoulderThen(null, [], [], 0));
            }

            var rows = await boulders.GetBoulderHoldsAtGenerationAsync(boulderId, shown, ct: ct);
            return rows is null ? NotFound() : Ok(DeviceGenerationHolds.Of(boulder, shown, rows));
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }
    }

    /// <summary>The wall's panels at a generation: per grid cell the newest promoted panel at or below it.</summary>
    [HttpGet("api/v1/walls/{wallId:guid}/generations/{generation:int}/panels")]
    public async Task<IActionResult> GetPanels(
        Guid wallId,
        int generation,
        [FromServices] IWallPanelService panels,
        CancellationToken ct)
    {
        try
        {
            if (await CurrentGenerationAsync(wallId, ct) is not { } current || !Exists(generation, current))
            {
                return NotFound();
            }

            var rows = await panels.GetPanelsAsync(wallId, generation, ct);
            var types = await ContentTypesAsync(wallId, [.. rows.Select(p => p.Id)], ct);
            return Ok(new DeviceGenerationPanels(
                generation,
                [.. rows.Select(p => new WallDocumentPanel(p.Id, p.Col, p.Row, p.Generation, p.PhotoSha, types.GetValueOrDefault(p.Id) ?? Jpeg))]));
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }
    }

    /// <summary>A generation the wall has or had: from 0 up to today's.</summary>
    private static bool Exists(int generation, int current) => generation >= 0 && generation <= current;

    /// <summary>The wall's current generation, or null when the caller cannot see the wall (the membership filter).</summary>
    private async Task<int?> CurrentGenerationAsync(Guid wallId, CancellationToken ct)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return await db.Walls.AsNoTracking()
            .Where(w => w.Id == wallId)
            .Select(w => (int?)w.CurrentGeneration)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<Dictionary<Guid, string?>> ContentTypesAsync(Guid wallId, List<Guid> panelIds, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        return await db.WallPanels.AsNoTracking()
            .Where(p => p.WallId == wallId && panelIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.PhotoContentType, ct);
    }
}
