// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>What a product merge does to the walls: their own versions move along, and their holds keep their set names.</summary>
internal static class HoldProductWallMerge
{
    /// <summary>The set each wall sees of each product before anything is written.</summary>
    public static async Task<List<(Guid Wall, Guid Product, List<HoldSetMember>? Set)>> SetsAsync(
        BlocwerkDbContext db, params HoldProduct[] products)
    {
        var ids = products.Select(p => p.Id).ToList();
        var own = await db.WallHoldProducts.AsNoTracking().Where(o => ids.Contains(o.ProductId)).ToListAsync();
        var walls = await db.Holds.IgnoreQueryFilters().Where(h => h.HoldProductId != null && ids.Contains(h.HoldProductId.Value))
            .Select(h => h.WallId).Distinct().ToListAsync();
        return [.. walls.SelectMany(wall => products.Select(p =>
        {
            var mine = own.FirstOrDefault(o => o.WallId == wall && o.ProductId == p.Id);
            return (wall, p.Id, mine?.Changed.HasFlag(WallProductFields.SetMembers) == true ? mine.SetMembers : p.SetMembers);
        }))];
    }

    /// <summary>
    /// Moves the merged product's wall versions to the kept one (where a wall has both, the kept one's fields win), then
    /// drops what now equals the shared product.
    /// </summary>
    public static async Task MoveVersionsAsync(BlocwerkDbContext db, HoldProduct from, HoldProduct into)
    {
        var rows = await db.WallHoldProducts.Where(o => o.ProductId == from.Id || o.ProductId == into.Id).ToListAsync();
        foreach (var moving in rows.Where(o => o.ProductId == from.Id).ToList())
        {
            var kept = rows.FirstOrDefault(o => o.WallId == moving.WallId && o.ProductId == into.Id);
            // A wall's own set comes under the kept product's ids where the names are the same: its shared shapes show there.
            if (moving.Changed.HasFlag(WallProductFields.SetMembers))
            {
                moving.SetMembers = WallProductValues.KeepingIds(moving.SetMembers, into.SetMembers);
            }

            if (kept is null)
            {
                moving.ProductId = into.Id;
                moving.Version++;
                continue;
            }

            WallProductValues.Combine(moving, kept);
            kept.InQueue |= moving.InQueue;
            kept.Version++;
            db.WallHoldProducts.Remove(moving);
            rows.Remove(moving);
        }

        Prune(db, rows, into);
    }

    /// <summary>
    /// After a change of an approved shared product, saved in the same transaction: its row is locked by that write, so no
    /// wall writes meanwhile.
    /// </summary>
    public static async Task PruneAsync(BlocwerkDbContext db, HoldProduct shared)
    {
        if (shared.Approval != HoldApproval.Approved)
        {
            return;
        }

        Prune(db, await db.WallHoldProducts.Where(o => o.ProductId == shared.Id).ToListAsync(), shared);
        await db.SaveChangesAsync();
    }

    /// <summary>Drops from each version what equals the shared product, and versions that say nothing any more.</summary>
    public static void Prune(BlocwerkDbContext db, IEnumerable<WallHoldProduct> rows, HoldProduct shared)
    {
        foreach (var row in rows)
        {
            var had = row.Changed;
            WallProductValues.Prune(row, shared);
            if (row.Changed == WallProductFields.None)
            {
                db.WallHoldProducts.Remove(row);
            }
            else if (row.Changed != had)
            {
                row.Version++;
            }
        }
    }

    /// <summary>Renames the holds into the kept product's sets as each wall sees them now; returns how many live holds lost theirs, and where.</summary>
    public static async Task<(int Lost, IReadOnlyCollection<Guid> Walls)> RemapAsync(
        BlocwerkDbContext db, HoldProduct into, IEnumerable<(Guid Wall, Guid Product, List<HoldSetMember>? Set)> before)
    {
        var lost = 0;
        HashSet<Guid> walls = [];
        var own = await db.WallHoldProducts.AsNoTracking()
            .Where(o => o.ProductId == into.Id && (o.Changed & WallProductFields.SetMembers) != 0)
            .ToDictionaryAsync(o => o.WallId, o => o.SetMembers);
        foreach (var (wall, product, set) in before)
        {
            var after = own.TryGetValue(wall, out var mine) ? mine : into.SetMembers;
            var here = await HoldSetRemap.WallAsync(db, wall, product, set, after);
            lost += here;
            if (here > 0)
            {
                walls.Add(wall);
            }
        }

        return (lost, walls);
    }
}
