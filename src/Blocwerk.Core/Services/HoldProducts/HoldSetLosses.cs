// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>How many live holds would lose their set name when their wall's set becomes another one.</summary>
internal static class HoldSetLosses
{
    /// <summary>Live holds of the product on <paramref name="walls"/> named by an id of <paramref name="now"/> that <paramref name="then"/> lacks.</summary>
    public static async Task<int> CountAsync(
        BlocwerkDbContext db, Guid productId, IEnumerable<Guid> walls,
        IEnumerable<HoldSetMember>? now, IEnumerable<HoldSetMember>? then, CancellationToken ct = default)
    {
        var lost = (now ?? []).Select(m => (Guid?)m.Id).Except((then ?? []).Select(m => (Guid?)m.Id)).ToList();
        if (lost.Count == 0)
        {
            return 0;
        }

        var count = 0;
        foreach (var wallId in walls)
        {
            var generation = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.CurrentGeneration).FirstOrDefaultAsync(ct);
            var panels = await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct);
            count += await LiveWallHolds.Query(db, wallId, generation, panels)
                .CountAsync(h => h.HoldProductId == productId && lost.Contains(h.SetMemberId), ct);
        }

        return count;
    }

    /// <summary>The walls that show the shared set of a product: those with holds of it and no set of their own.</summary>
    public static async Task<List<Guid>> SharedSetWallsAsync(BlocwerkDbContext db, Guid productId, CancellationToken ct = default)
    {
        var own = await db.WallHoldProducts.AsNoTracking()
            .Where(o => o.ProductId == productId && (o.Changed & WallProductFields.SetMembers) != 0)
            .Select(o => o.WallId).ToListAsync(ct);
        return [.. (await HoldProductQueries.WallsShowingAsync(db, [productId], ct)).Except(own)];
    }

    public static void EnsureConfirmed(int losses, int confirmed)
    {
        if (losses > confirmed)
        {
            throw new HoldSetNamesWouldBeLostException(losses);
        }
    }
}
