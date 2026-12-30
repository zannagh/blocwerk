// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The revise page's pre-selection for the companion app: the boulder's holds carried onto today's wall through hold
/// lineage (<see cref="IBoulderService.GetRevisePrefillAsync"/>), fed the same live holds and live panels as the web
/// page. Like the web, a failed lineage read falls back to the holds that are still on the wall unchanged.
/// </summary>
/// <remarks>
/// A linked device key only, counted in the key's sync bucket, never cached. The same right as revising: the creator, a
/// setter of the boulder or a wall admin (403 for other members); a wall the caller is not a member of, an unknown
/// boulder and a boulder of another wall answer a bare 404.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/boulders/{boulderId:guid}/revise-prefill")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeySyncRateLimit]
[Produces("application/json")]
public sealed class DeviceRevisePrefillController : ControllerBase
{
    private readonly IDbContextFactory<BlocwerkDbContext> contexts;
    private readonly ICurrentUserService currentUser;
    private readonly IBoulderService boulders;

    public DeviceRevisePrefillController(IDbContextFactory<BlocwerkDbContext> contexts, ICurrentUserService currentUser, IBoulderService boulders)
    {
        this.contexts = contexts;
        this.currentUser = currentUser;
        this.boulders = boulders;
    }

    /// <summary>The holds to pre-select, how many could not be carried, and the panel to open on.</summary>
    [HttpGet]
    [ProducesResponseType<DeviceRevisePrefill>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(
        Guid wallId,
        Guid boulderId,
        [FromServices] IWallService walls,
        [FromServices] IWallPanelService panels,
        CancellationToken ct)
    {
        WallCaller? caller;
        Boulder? boulder;
        try
        {
            caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
            boulder = caller is { IsMember: true } ? await boulders.GetBoulderAsync(boulderId) : null;
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }

        if (caller is null || boulder is null || boulder.WallId != wallId)
        {
            return NotFound();
        }

        if (boulder.CreatedByUserId != caller.UserId && boulder.Setters.All(s => s.UserId != caller.UserId) && !caller.IsAdmin)
        {
            return DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, BoulderService.CreatorOrAdminRevisionMessage);
        }

        var liveHolds = (await walls.GetWallAsync(wallId))?.Holds.ToList() ?? [];
        var livePanels = (await panels.GetPanelsAsync(wallId)).Where(p => p.IsLive).ToList();
        return Ok(await PrefillAsync(boulder, liveHolds, livePanels, ct));
    }

    private async Task<DeviceRevisePrefill> PrefillAsync(Boulder boulder, List<Hold> liveHolds, List<WallPanelInfo> livePanels, CancellationToken ct)
    {
        RevisePrefill? prefill;
        try
        {
            prefill = await boulders.GetRevisePrefillAsync(boulder.Id, liveHolds, livePanels, ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or DbException or TimeoutException)
        {
            Log.Warning(ex, "Revise pre-selection by hold lineage failed for boulder {BoulderId}", boulder.Id);
            prefill = null;
        }

        if (prefill is null)
        {
            // As the web: without lineage only an identity carry is certain, and nothing is guessed.
            var live = liveHolds.Select(h => h.Id).ToHashSet();
            var carried = boulder.BoulderHolds
                .Where(bh => live.Contains(bh.HoldId))
                .Select(bh => new DeviceRevisePrefillHold(bh.HoldId, bh.Type.ToString(), bh.Usage.ToString(), false))
                .ToList();
            return new DeviceRevisePrefill(carried, 0, 0, null);
        }

        return new DeviceRevisePrefill(
            prefill.Picks
                .Select(p => new DeviceRevisePrefillHold(
                    p.HoldId,
                    p.Type.ToString(),
                    p.Usage.ToString(),
                    p.Source is RevisePickSource.Guessed or RevisePickSource.LineageChanged))
                .ToList(),
            prefill.UnmappedHoldIds.Count,
            prefill.SplitHoldIds.Count,
            prefill.StartPanelId);
    }
}
