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
    /// <summary>Merges product <paramref name="from"/> into <paramref name="into"/> (both tracked). Returns the holds moved.</summary>
    public static async Task<int> ProductAsync(BlocwerkDbContext db, HoldProduct from, HoldProduct into)
    {
        from.MergedIntoId = into.Id;
        await HoldProductLocks.ProductsAsync(db, await db.HoldProducts.Where(p => p.MergedIntoId == from.Id).Select(p => p.Id).ToListAsync());
        await db.HoldProducts.Where(p => p.MergedIntoId == from.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.MergedIntoId, into.Id));

        // The one that stays keeps its own link and picture; the merged one's fill only what it lacks.
        into.BuyUrl ??= from.BuyUrl;
        if (into.Image is null && from.Image is not null)
        {
            (into.Image, into.ImageContentType, into.ImageSha256) = (from.Image, from.ImageContentType, from.ImageSha256);
        }

        into.UpdatedAt = DateTimeOffset.UtcNow;
        return await HoldProductFeed.RepointHoldsAsync(db, from.Id, into.Id);
    }

    /// <summary>
    /// Merges manufacturer <paramref name="from"/> into <paramref name="into"/> (both tracked): its products move over,
    /// and one whose name the target already has is merged into the target's. Returns the holds moved.
    /// </summary>
    public static async Task<int> ManufacturerAsync(BlocwerkDbContext db, HoldManufacturer from, HoldManufacturer into)
    {
        from.MergedIntoId = into.Id;
        await HoldProductLocks.ManufacturersAsync(db, await db.HoldManufacturers.Where(m => m.MergedIntoId == from.Id).Select(m => m.Id).ToListAsync());
        await db.HoldManufacturers.Where(m => m.MergedIntoId == from.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.MergedIntoId, into.Id));

        var moving = await db.HoldProducts.Where(p => p.ManufacturerId == from.Id).ToListAsync();
        var targets = await db.HoldProducts.Where(p => p.ManufacturerId == into.Id && p.MergedIntoId == null).ToListAsync();
        var moved = 0;
        foreach (var product in moving)
        {
            var twin = product.MergedIntoId is null ? targets.FirstOrDefault(t => t.MatchKey == product.MatchKey) : null;
            if (twin is not null)
            {
                moved += await ProductAsync(db, product, twin);
            }

            product.ManufacturerId = into.Id;
        }

        return moved;
    }
}
