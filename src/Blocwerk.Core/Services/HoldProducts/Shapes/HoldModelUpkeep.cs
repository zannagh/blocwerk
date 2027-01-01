// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>Keeps rows and files in step when sets change and shapes are replaced.</summary>
internal static class HoldModelUpkeep
{
    /// <summary>
    /// Runs <paramref name="change"/> and then removes the files its rows no longer name. Only after it committed: a
    /// change that was rolled back leaves every file where it is.
    /// </summary>
    public static async Task<T> ForgettingAsync<T>(
        BlocwerkDbContext db, HoldModelFiles? files, IReadOnlyCollection<Guid> productIds, Func<Task<T>> change)
    {
        var before = await NamesAsync(db, productIds);
        var result = await change();
        if (files is not null && before.Count > 0)
        {
            var named = await db.HoldProductModels.IgnoreQueryFilters()
                .Where(m => before.Contains(m.FileName)).Select(m => m.FileName).ToListAsync();
            files.Delete(before.Except(named));
        }

        return result;
    }

    /// <summary>
    /// Removes the shapes of set holds that are no more: a wall's where its set lost the hold, the shared one once
    /// neither the shared set nor any wall's own has it. Saves.
    /// </summary>
    public static async Task PruneAsync(BlocwerkDbContext db, Guid productId)
    {
        var rows = await db.HoldProductModels.Where(m => m.ProductId == productId).ToListAsync();
        if (rows.Count == 0)
        {
            return;
        }

        var shared = await db.HoldProducts.AsNoTracking().Where(p => p.Id == productId).Select(p => p.SetMembers).SingleAsync();
        var own = await db.WallHoldProducts.AsNoTracking()
            .Where(o => o.ProductId == productId && (o.Changed & WallProductFields.SetMembers) != 0)
            .ToDictionaryAsync(o => o.WallId, o => o.SetMembers);
        var everywhere = own.Values.SelectMany(HoldModelViews.Keys).Concat(HoldModelViews.Keys(shared)).ToHashSet();
        db.HoldProductModels.RemoveRange(rows.Where(row => row.WallId is { } wall
            ? !HoldModelViews.Keys(own.TryGetValue(wall, out var set) ? set : shared).Contains(row.SetMemberId)
            : !everywhere.Contains(row.SetMemberId)));
        await db.SaveChangesAsync();
    }

    private static Task<List<string>> NamesAsync(BlocwerkDbContext db, IReadOnlyCollection<Guid> productIds) =>
        db.HoldProductModels.IgnoreQueryFilters().Where(m => productIds.Contains(m.ProductId)).Select(m => m.FileName).ToListAsync();
}
