// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Data;
using Blocwerk.Core.Directions;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Assets.DataDocs;

/// <summary>
/// Builds the <c>holds</c> document: the wall's live holds (<see cref="LiveWallHolds.Query"/>), the same for every
/// class, except that only the wall's hold editors read the pull directions a model suggests. Holds are wall geometry, not
/// boulders, so no class's set differs; what the update procedure keeps on a hold (detection, review, staged generations) is
/// left out.
/// </summary>
internal static class HoldsDocumentBuilder
{
    public static async Task<HoldsDocument?> BuildAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct, bool suggestions = false)
    {
        var generation = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.Id == wallId)
            .Select(w => (int?)w.CurrentGeneration)
            .FirstOrDefaultAsync(ct);
        if (generation is null)
        {
            return null;
        }

        // The generation is read once, above: a wall deleted from here on gives an empty read and the check below, not
        // QueryAsync's "Wall not found" (a 500 on a route a share link reaches).
        var panels = await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct);
        var holds = await LiveWallHolds.Query(db, wallId, generation.Value, panels).AsNoTracking()
            .Select(h => new
            {
                h.Id, h.WallPanelId, h.Generation, h.X, h.Y, h.Radius, h.Color, h.Category, h.HandType, h.IsOnKickboard,
                h.IsVirtual, Kept = h.KeptUnconfirmedGeneration != null, h.StackedOnHoldId, h.ShapePoints,
                h.ShapeControlPoints, h.ShapeHoles, h.PullDx, h.PullDy, h.HoldProductId, h.SetMemberId, h.Mount, h.SqueezeDx, h.SqueezeDy,
                h.ProposedPullDx, h.ProposedPullDy, h.ProposedPullCertainty,
                h.TurnDeg, h.TurnFrameId, h.UseWallArrow, h.ForHand,
            })
            .ToListAsync(ct);

        if (!await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == wallId, ct))
        {
            return null;
        }

        // A hold may still name a product that was merged (a journal revert, an edit that raced the merge): the document
        // names the live product it became, and lists that one.
        var live = await HoldProductQueries.ResolveManyAsync(db, holds.Select(h => h.HoldProductId).OfType<Guid>(), ct);
        Guid? Live(Guid? id) => id is { } p && live.TryGetValue(p, out var l) ? l : null;
        var documented = holds.OrderBy(h => h.Id).Select(h => HoldsDocumentGrip.With(new HoldsDocumentHold(
            h.Id,
            h.WallPanelId,
            h.Generation,
            h.X,
            h.Y,
            h.Radius,
            h.Color,
            h.Category.ToString(),
            h.HandType?.ToString(),
            h.IsOnKickboard,
            h.IsVirtual,
            h.Kept,
            h.StackedOnHoldId,
            DocumentPoints.From(h.ShapePoints),
            DocumentPoints.From(h.ShapeControlPoints),
            DocumentPoints.Rings(h.ShapeHoles),
            Pull: null,
            Live(h.HoldProductId),
            Squeeze: null,
            suggestions && h.PullDx is null ? ProposedPull.Of(h.ProposedPullDx, h.ProposedPullDy, h.ProposedPullCertainty) : null),
            new StoredDirections(
                h.PullDx, h.PullDy, h.SqueezeDx, h.SqueezeDy, h.TurnDeg, h.TurnFrameId, h.UseWallArrow, h.ForHand, h.Radius))).ToList();
        var products = await HoldsDocumentProducts.ViewsAsync(db, wallId, documented.Select(h => h.Product), ct);
        var places = holds.ToDictionary(h => h.Id, h => (h.SetMemberId, h.Mount));
        var placed = documented.ConvertAll(h => HoldsDocumentProducts.Place(h, places[h.Id].SetMemberId, places[h.Id].Mount, products));
        return new HoldsDocument(DataDocumentSchema.Version, wallId, generation.Value, placed, HoldsDocumentProducts.Map(wallId, products));
    }
}
