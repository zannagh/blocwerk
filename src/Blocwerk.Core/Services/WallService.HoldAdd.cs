// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldStacks;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    public async Task<Hold> AddHoldAsync(Guid wallId, double x, double y, double radius, string? color, HoldCategory category = HoldCategory.Hand, List<ShapePoint>? shapePoints = null, bool isVirtual = false, HoldMaterial? material = null, HoldHandType? handType = null, Guid? wallPanelId = null, ShapePoint? pull = null, Guid? productId = null, ShapePoint? squeeze = null, List<ShapePoint>? shapeControlPoints = null, string? name = null, bool isOnKickboard = false, HoldProducts.HoldSetPlace place = default)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.AddHold", wallId);
        try
        {
            HoldNameTooLongException.ThrowIfTooLong(name);
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Placing an ACTUAL hold is an editor capability (owner/admin/moderator). Placing a
            // VIRTUAL placeholder hold is a plain member capability used while building a boulder, so
            // it is only gated by wall membership (already enforced by the wall query filter). A
            // virtual hold can become actual only via the editor-gated PromoteVirtualHoldAsync, so
            // exempting virtual creation here grants no editor privilege.
            if (!isVirtual)
            {
                await WallAdminGuard.EnsureWallEditorAsync(db, wallId, user.Id, CancellationToken.None);
            }

            var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for add hold by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            var targetGen = wall.StagedAt != null ? wall.CurrentGeneration + 1 : wall.CurrentGeneration;
            var stamp = await ResolvePanelStampAsync(db, wall, wallPanelId);
            if (stamp is { } panelStamp)
            {
                targetGen = panelStamp.Generation;
            }

            var hold = new Hold
            {
                WallId = wallId,
                WallPanelId = stamp?.PanelId,
                X = x,
                Y = y,
                Radius = radius,
                Color = color,
                Material = material,
                Category = category,
                HandType = handType,
                Name = name,
                IsOnKickboard = isOnKickboard,
                IsAutoDetected = false,
                IsVirtual = isVirtual,
                Generation = targetGen,
            };
            HoldOutlineSpline.Store(hold, shapePoints, shapeControlPoints);
            hold.SetPull(pull);
            hold.SetSqueeze(squeeze);
            hold.HoldProductId = await HoldProducts.HoldProductQueries.CurrentForHoldAsync(db, productId);
            await HoldProducts.HoldPlaceInProduct.WriteAsync(
                db, hold, false, FieldUpdate<Guid?>.Set(place.SetMemberId), FieldUpdate<HoldMounts?>.Set(place.Mount));

            db.Holds.Add(hold);
            await HoldStacker.StackNewAsync(db, [hold]);
            await db.SaveChangesAsync();
            if (!isVirtual && hold.WallPanelId is not null)
            {
                // The 3D model follows in the background: placed from its panel photo, proposals it covers resolved.
                refinementQueue?.Enqueue(wallId, [hold.Id]);
            }

            BlocwerkMetrics.RecordHoldAdded(wallId);
            await _activityLogService.LogAsync(wallId, null, ActivityType.HoldAdded);
            _logger.LogInformation("Hold {HoldId} added to wall {WallId} at generation {Generation} by {UserId}", hold.Id, wallId, targetGen, user.Id);
            return hold;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Resolves the panel stamp for a hold placed while a specific panel was on screen: the panel
    /// row plus the generation that panel's own reads key on. Returns null — meaning "no panel, keep
    /// the wall-level generation", exactly as before — when no panel was given, the panel doesn't
    /// belong to this wall, or a wall update is currently staged. Refuses a panel a newer photo has replaced.
    /// </summary>
    /// <remarks>
    /// Two things this must not get wrong.
    /// Generation: panel reads filter on <c>panel.Generation</c> (WallPanelService.Reads), never on
    /// <c>wall.CurrentGeneration</c> — after a subset promote a panel left untouched stays on an
    /// older generation, so stamping the wall's number would hide the hold from that panel's overlay.
    /// Staging: while <c>wall.StagedAt</c> is set the hold belongs to the staged set at
    /// <c>CurrentGeneration + 1</c>, whose panels don't exist yet under these ids; pinning it to a
    /// live panel would make it disappear at promotion. In that case no stamp is taken and the hold
    /// behaves exactly as it did before (null panel, rendered on the centre panel by the viewer).
    /// </remarks>
    private static async Task<(Guid PanelId, int Generation)?> ResolvePanelStampAsync(
        BlocwerkDbContext db,
        Wall wall,
        Guid? wallPanelId)
    {
        if (wallPanelId is not { } panelId || wall.StagedAt != null)
        {
            return null;
        }

        var panel = await db.WallPanels
            .AsNoTracking()
            .Where(p => p.Id == panelId && p.WallId == wall.Id && p.Photo != null)
            .Select(p => new { p.Id, p.Generation })
            .FirstOrDefaultAsync();
        if (panel is null)
        {
            return null;
        }

        // A panel a newer photo has replaced keeps its Photo, but the wall no longer shows it: a hold stamped onto it
        // would be invisible from the start.
        if (!(await LiveWallHolds.LoadPanelIdsAsync(db, wall.Id)).Contains(panel.Id))
        {
            throw new UserFacingException(LiveWallHolds.PanelReplaced);
        }

        return (panel.Id, panel.Generation);
    }

    /// <summary>
    /// The wall's live CENTER panel (Col 0, Row 0, latest generation carrying bytes), or null when the
    /// wall has none. This is the panel the viewer already draws a panel-less hold on
    /// (BoulderDetail/BoulderCreate/BoulderRevise all fall back to the center), so stamping it is a
    /// data-only clarification and never moves a hold that renders today.
    /// </summary>
    /// <remarks>
    /// Same staging rule as <see cref="ResolvePanelStampAsync"/>: while <c>wall.StagedAt</c> is set the
    /// hold belongs to the staged set at <c>CurrentGeneration + 1</c>, and pinning it to a live panel
    /// would make it vanish at promotion — so no stamp is taken and the null-panel center fallback
    /// keeps rendering it.
    /// </remarks>
    private static async Task<Guid?> ResolveCenterPanelStampAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var stagedAt = await db.Walls
            .AsNoTracking()
            .Where(w => w.Id == wallId)
            .Select(w => w.StagedAt)
            .FirstOrDefaultAsync(ct);
        if (stagedAt != null)
        {
            return null;
        }

        return await db.WallPanels
            .AsNoTracking()
            .Where(p => p.WallId == wallId && p.Col == 0 && p.Row == 0 && p.Photo != null)
            .OrderByDescending(p => p.Generation)
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// Gives a hold that becomes a real one the live center panel if it has none, and its panel's generation if its own
    /// is newer: the panel's lists and the merge tool read by the panel's generation, so they would leave it out. That
    /// happens on a panel the last wall update did not re-shoot. Nothing changes without a panel that has a photo.
    /// </summary>
    private static async Task StampPanelAsync(BlocwerkDbContext db, Hold hold, CancellationToken ct)
    {
        hold.WallPanelId ??= await ResolveCenterPanelStampAsync(db, hold.WallId, ct);
        var generation = await db.WallPanels
            .Where(p => p.Id == hold.WallPanelId && p.Photo != null)
            .Select(p => (int?)p.Generation)
            .FirstOrDefaultAsync(ct);
        if (generation < hold.Generation)
        {
            hold.Generation = generation.Value;
        }
    }

    /// <summary>
    /// Moves the merge survivor onto the panel its new geometry belongs to. The survivor has just
    /// adopted the detected hold's coordinates, and those are panel-LOCAL — kept on another panel they
    /// would be drawn against the wrong image — so it takes the target's panel AND that panel's
    /// generation, the pair the panel overlay reads key on together. Only a LIVE target panel is
    /// adopted: inheriting a superseded panel row would drop the survivor out of the live-panel window.
    /// A target with no panel (legacy single-image row) leaves the survivor's own stamp alone, and a
    /// survivor that still has none falls back to the live center panel it already renders on.
    /// </summary>
    private static async Task AdoptMergedPanelStampAsync(
        BlocwerkDbContext db,
        Hold survivor,
        Hold target,
        CancellationToken ct)
    {
        if (target.WallPanelId is { } targetPanelId
            && await db.WallPanels.AnyAsync(p => p.Id == targetPanelId && p.Photo != null, ct))
        {
            survivor.WallPanelId = targetPanelId;
            survivor.Generation = target.Generation;
        }

        await StampPanelAsync(db, survivor, ct);
    }
}
