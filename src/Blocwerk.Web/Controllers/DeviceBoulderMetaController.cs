// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.HoldMoves;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The people and flags of a wall's boulders for the companion app (<see cref="DeviceBoulderMeta"/>): creator and setter
/// ids, beta clips, review state, and whether the caller may edit each. They are served here, to members only, and not
/// written into the <c>boulders</c> document, which by design carries no user id: a share link reads that document too.
/// </summary>
/// <remarks>
/// A linked device key only, members of the wall only (a bare 404 for anyone else), counted in the key's sync bucket,
/// never cached. Every boulder a member sees on the web is listed, drafts and the archive included. The feed's
/// <c>boulder.changed</c> and <c>video.added</c> / <c>video.deleted</c> rows say when to read it again.
/// </remarks>
[ApiController]
[Route("api/v1/walls/{wallId:guid}/boulder-meta")]
[Authorize(Policy = BlocwerkPolicies.DeviceApiKey, AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[DeviceKeyOnly]
[DeviceKeySyncRateLimit]
[Produces("application/json")]
public sealed class DeviceBoulderMetaController : ControllerBase
{
    private readonly IDbContextFactory<BlocwerkDbContext> contexts;
    private readonly ICurrentUserService currentUser;

    public DeviceBoulderMetaController(IDbContextFactory<BlocwerkDbContext> contexts, ICurrentUserService currentUser)
    {
        this.contexts = contexts;
        this.currentUser = currentUser;
    }

    /// <summary>One entry per boulder of the wall, ordered by id.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DeviceBoulderMeta>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid wallId, CancellationToken ct)
    {
        WallCaller? caller;
        try
        {
            caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }

        if (caller is not { IsMember: true })
        {
            return NotFound();
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = caller.UserId;
        var clips = db.BetaVideos.ListedFor(caller.UserId);
        var rows = await db.Boulders.AsNoTracking()
            .Where(b => b.WallId == wallId && db.Walls.Any(w => w.Id == b.WallId))
            .Select(b => new
            {
                b.Id,
                b.CreatedByUserId,
                b.NeedsReview,
                b.IsHistoric,
                b.IsDraft,
                b.IsArchived,
                Setters = b.Setters.Select(s => s.UserId).ToList(),
                HasBeta = clips.Any(v => v.BoulderId == b.Id),
            })
            .ToListAsync(ct);

        // A hidden account's boulder stays; its creator reads as nobody, like a kiosk's or an erased account's.
        var hidden = (await db.HiddenUserIds().ToListAsync(ct)).ToHashSet();
        var moved = await MovedHoldsAsync(db, wallId, ct);
        return Ok(rows
            .OrderBy(r => r.Id)
            .Select(r =>
            {
                var canEdit = r.CreatedByUserId == caller.UserId || r.Setters.Contains(caller.UserId) || caller.IsAdmin;
                return new DeviceBoulderMeta(
                    r.Id,
                    hidden.Contains(r.CreatedByUserId) ? GhostUser.Id : r.CreatedByUserId,
                    r.Setters.Order().ToList(),
                    r.HasBeta,
                    r.NeedsReview,
                    canEdit,
                    canEdit ? moved.GetValueOrDefault(r.Id) : null,
                    canEdit && !r.IsArchived && BoulderArchiving.Allows(r.IsHistoric, r.NeedsReview, r.IsDraft));
            })
            .ToList());
    }

    /// <summary>The moved or lost holds per boulder that needs review, in one read for the whole wall.</summary>
    private static async Task<Dictionary<Guid, int>> MovedHoldsAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        await db.Boulders.AsNoTracking()
            .Where(b => b.WallId == wallId && db.Walls.Any(w => w.Id == b.WallId))
            .OpenMoves(db)
            .GroupBy(m => m.BoulderId)
            .Select(g => new { BoulderId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.BoulderId, g => g.Count, ct);
}
