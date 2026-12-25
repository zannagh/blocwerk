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
    public async Task<Hold> UpdateHoldAsync(Guid holdId, HoldEdit edit)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.UpdateHold");
        try
        {
            HoldNameTooLongException.ThrowIfTooLong(edit.Name.Or(null));
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var hold = await db.Holds.FirstOrDefaultAsync(h => h.Id == holdId);
            if (hold == null)
            {
                _logger.LogWarning("Hold {HoldId} not found for update by {UserId}", holdId, user.Id);
                throw new HoldGoneException(holdId);
            }

            await WallAdminGuard.EnsureWallEditorAsync(db, hold.WallId, user.Id, CancellationToken.None);

            var wallStagedAt = await db.Walls.Where(w => w.Id == hold.WallId).Select(w => w.StagedAt).FirstOrDefaultAsync();
            bool isStaging = wallStagedAt != null;

            var (x, y, radius) = edit.KeepGeometry ? (hold.X, hold.Y, hold.Radius) : (edit.X, edit.Y, edit.Radius);
            var before = hold.Clone();
            bool positionChanged = Math.Abs(hold.X - x) > 0.0001 || Math.Abs(hold.Y - y) > 0.0001;

            // Every appearance field is tri-state: absent leaves it alone, present writes it — and a
            // present null CLEARS it. Geometry is the exception, it is always written.
            bool colorChanged = edit.Color.HasValue && hold.Color != edit.Color.Value;
            bool shapeChanged = edit.ShapePoints.HasValue;
            bool nameChanged = edit.Name.HasValue && hold.Name != edit.Name.Value;

            // Stale glyph measurements: a move invalidates the plane position, a real reshape the metric
            // size and pocket holes too (a radius change only counts on a plain circle). Evaluated against
            // the geometry BEFORE it is overwritten below.
            // A smooth outline is stored as the curve through its control points, so that curve is what the
            // reshape test compares.
            var newShape = shapeChanged ? HoldOutlineSpline.Outline(edit.ShapePoints.Value, edit.ShapeControlPoints) : hold.ShapePoints;
            bool reshaped = hold.IsReshape(radius, newShape);
            hold.InvalidateGlyphForEdit(positionChanged, reshaped);

            // An edit in the hold editor is a person looking at this hold: it is there (see Hold.KeptUnconfirmedGeneration).
            hold.KeptUnconfirmedGeneration = null;
            hold.X = x;
            hold.Y = y;
            hold.Radius = radius;
            hold.Color = edit.Color.Or(hold.Color);

            // A person set the colour (also to what was proposed): it is no longer the detection's proposal.
            if (edit.Color.HasValue && !(edit.ColorStillProposed && edit.Color.Value == hold.ProposedColor))
            {
                hold.ProposedColor = null;
            }

            hold.Material = edit.Material.Or(hold.Material);
            hold.HandType = edit.HandType.Or(hold.HandType);
            hold.Category = edit.Category.Or(hold.Category);
            hold.IsOnKickboard = edit.IsOnKickboard.Or(hold.IsOnKickboard);
            if (shapeChanged)
            {
                HoldOutlineSpline.Store(hold, edit.ShapePoints.Value, edit.ShapeControlPoints);
            }

            hold.Name = edit.Name.Or(hold.Name);
            if (edit.Pull.HasValue)
            {
                if (edit.Pull.Value is { } pull && !Hold.IsValidPull(pull))
                {
                    throw new UserFacingException("That pull direction has no direction on the photo. Draw it again.");
                }

                hold.SetPull(edit.Pull.Value);
            }

            if (edit.Squeeze.HasValue)
            {
                if (edit.Squeeze.Value is { } axis && !Hold.IsValidPull(axis))
                {
                    throw new UserFacingException("That squeeze axis has no direction on the photo. Draw it again.");
                }

                hold.SetSqueeze(edit.Squeeze.Value);
            }

            if (edit.Product.HasValue)
            {
                hold.HoldProductId = await HoldProducts.HoldProductQueries.CurrentForHoldAsync(db, edit.Product.Value);
            }

            HoldRevision.EnsureCurrent(db, hold, edit);
            if (edit.StackedOn.HasValue && edit.StackedOn.Value != hold.StackedOnHoldId)
            {
                await HoldStacker.SetBaseAsync(db, hold, edit.StackedOn.Value);
            }

            // Re-place / re-size in the same save: a reshape keeps the facet position, a move gets a new one
            // from the photo's markers or its placed neighbours, so the hold never drops out of 3D.
            var geometryEdited = positionChanged || reshaped;
            if (geometryEdited)
            {
                await HoldGlyphRefresher.TryRefreshAsync(db, [hold], _logger);
            }

            if (positionChanged)
            {
                // Big-wall panel edits pass flagBouldersOnMove:false — between two panel photos taken from
                // slightly different spots, a hold's position drifts by parallax, so a move alone must not
                // flag its boulders. There, "changed" is a manual per-hold decision (Mark modified / Mark
                // unchanged). The single-image editors keep the default, so a move still retires boulders.
                if (edit.FlagBouldersOnMove)
                {
                    var affectedBoulders = await db.BoulderHolds
                        .Where(bh => bh.HoldId == holdId)
                        .Select(bh => bh.Boulder)
                        .Where(b => !b.IsArchived)
                        .ToListAsync();

                    foreach (var boulder in affectedBoulders)
                    {
                        if (isStaging)
                        {
                            boulder.NeedsReview = true;
                        }
                        else if (!boulder.IsHistoric)
                        {
                            boulder.IsHistoric = true;
                        }
                    }
                }

                BlocwerkMetrics.RecordHoldUpdated(hold.WallId, "moved");
                await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldMoved);
            }
            else if (nameChanged)
            {
                BlocwerkMetrics.RecordHoldUpdated(hold.WallId, "named");
                await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldNamed, hold.Name);
            }
            else if (colorChanged)
            {
                BlocwerkMetrics.RecordHoldUpdated(hold.WallId, "color");
                await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldColorChanged);
            }
            else if (shapeChanged)
            {
                BlocwerkMetrics.RecordHoldUpdated(hold.WallId, "shape");
                await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldShapeChanged);
            }

            // The hold and every linked twin it changes are saved together in ONE journal batch, so undoing
            // the edit reverts both. The edited hold is the source: its new appearance (colour, material, usage,
            // grip type, kickboard, name) wins verbatim on the twins; geometry stays per panel.
            using (_changeJournal?.BeginBatch("hold-edit", ChangeJournalScopeKind.Wall, hold.WallId))
            {
                await SyncLinkedAppearanceAsync(db, before, hold);
                await HoldRevision.SaveEditAsync(db, holdId, edit);
            }

            if (geometryEdited)
            {
                refinementQueue?.Enqueue(hold.WallId, [hold.Id]);
            }

            _logger.LogInformation("Hold {HoldId} on wall {WallId} updated by {UserId} (moved: {Moved}, renamed: {Renamed}, recolored: {Recolored}, reshaped: {Reshaped})", holdId, hold.WallId, user.Id, positionChanged, nameChanged, colorChanged, shapeChanged);
            return hold;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// After a live edit, propagates the edited hold's appearance (Name/Color/Material/Category/HandType)
    /// to every hold transitively linked to it on the same wall — the same physical hold seen on other
    /// panels. The EDITED hold is the source here (its new values win, regardless of centrality). Only
    /// the properties the edit changed, verbatim, on the live twins, whatever their panels' generations. An edited hold that
    /// is not live itself (staged, or of an older photo) reaches those of its own generation.
    /// No SaveChanges: the caller saves it with the edit.
    /// A blank source name is skipped rather than propagated, so an edit to an unnamed hold can never
    /// blank a named twin. Geometry stays per-panel: ShapePoints/X/Y/Radius describe one photograph.
    /// </summary>
    private static async Task SyncLinkedAppearanceAsync(BlocwerkDbContext db, Hold before, Hold source)
    {
        var links = await db.HoldLinks
            .Where(l => l.WallId == source.WallId)
            .Select(l => new HoldLinkPair(l.HoldAId, l.HoldBId))
            .ToListAsync();
        if (links.Count == 0)
        {
            return;
        }

        var holdIds = links.SelectMany(l => new[] { l.HoldAId, l.HoldBId }).Distinct().ToList();
        if (!holdIds.Contains(source.Id))
        {
            return;
        }

        var component = HoldPropertySync.ConnectedComponents(holdIds, links)
            .FirstOrDefault(c => c.Contains(source.Id));
        if (component is null || component.Count < 2)
        {
            return;
        }

        var twinIds = component.Where(id => id != source.Id).ToList();
        var live = await LiveWallHolds.QueryAsync(db, source.WallId);
        var reached = await live.AnyAsync(h => h.Id == source.Id) ? live : db.Holds.Where(h => h.Generation == source.Generation);
        var twins = await reached.Where(h => twinIds.Contains(h.Id)).ToListAsync();
        var pullEdited = before.PullDx != source.PullDx || before.PullDy != source.PullDy
            || before.SqueezeDx != source.SqueezeDx || before.SqueezeDy != source.SqueezeDy;
        var sizes = pullEdited
            ? await LookOver.LookOverFrameSource.SizesAsync(db, [.. twins.Append(source).Select(h => h.WallPanelId).OfType<Guid>().Distinct()], CancellationToken.None)
            : null;
        foreach (var twin in twins)
        {
            HoldPropertySync.CopyChangedAppearance(before, source, twin, sizes);
        }
    }
}
