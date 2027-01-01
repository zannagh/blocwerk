// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// The writes of a merge, inside the caller's transaction. A merged row is kept and points at the row it became; rows
/// already merged into it are pointed further, so a merge is never more than one step to follow. Holds are moved with
/// one bulk update that counts their revision up (an editor holding the old product sees its copy is stale).
/// </summary>
internal static class HoldProductMerge
{
    /// <summary>
    /// Merges product <paramref name="from"/> into <paramref name="into"/> (both tracked). <paramref name="take"/> names
    /// the fields that differ where the merged product's value is the one to keep.
    /// </summary>
    public static async Task<MergeOutcome> ProductAsync(
        BlocwerkDbContext db, HoldProduct from, HoldProduct into, WallProductFields take = WallProductFields.None)
    {
        var sets = await HoldProductWallMerge.SetsAsync(db, from, into);
        var shapes = await Shapes.HoldModelMoves.BeforeAsync(db, from, into);
        from.MergedIntoId = into.Id;
        await HoldProductLocks.ProductsAsync(db, await db.HoldProducts.Where(p => p.MergedIntoId == from.Id).Select(p => p.Id).ToListAsync());
        await db.HoldProducts.Where(p => p.MergedIntoId == from.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.MergedIntoId, into.Id));

        // The one that stays keeps what it says; the merged one's fills what it lacks, or what the admin picked.
        var (buyUrl, image) = (into.BuyUrl, into.Image);
        WallProductValues.Merge(from, into, take);
        WallProductValues.ToProposalAfterMerge(into, buyUrl, image, take);
        into.UpdatedAt = DateTimeOffset.UtcNow;
        await HoldProductWallMerge.MoveVersionsAsync(db, from, into);
        await db.SaveChangesAsync();
        var shapesLost = await shapes.MoveAsync(db, into);
        var (lost, walls) = await HoldProductWallMerge.RemapAsync(db, into, sets);
        return new MergeOutcome(await HoldProductFeed.RepointHoldsAsync(db, from.Id, into.Id), lost, walls, shapesLost);
    }

    /// <summary>
    /// Merges manufacturer <paramref name="from"/> into <paramref name="into"/> (both tracked): its products move over,
    /// and one whose name the target already has is merged into the target's.
    /// </summary>
    public static async Task<MergeOutcome> ManufacturerAsync(BlocwerkDbContext db, HoldManufacturer from, HoldManufacturer into)
    {
        from.MergedIntoId = into.Id;
        await HoldProductLocks.ManufacturersAsync(db, await db.HoldManufacturers.Where(m => m.MergedIntoId == from.Id).Select(m => m.Id).ToListAsync());
        await db.HoldManufacturers.Where(m => m.MergedIntoId == from.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.MergedIntoId, into.Id));

        var moving = await db.HoldProducts.Where(p => p.ManufacturerId == from.Id).ToListAsync();
        var targets = await db.HoldProducts.Where(p => p.ManufacturerId == into.Id && p.MergedIntoId == null).ToListAsync();
        var outcome = MergeOutcome.None;
        foreach (var product in moving)
        {
            var twin = product.MergedIntoId is null ? targets.FirstOrDefault(t => t.MatchKey == product.MatchKey) : null;
            if (twin is not null)
            {
                outcome = outcome.Add(await ProductAsync(db, product, twin));
            }

            product.ManufacturerId = into.Id;
        }

        return outcome;
    }
}
