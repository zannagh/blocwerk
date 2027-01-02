// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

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

    /// <summary>Gives the shapes without a frame theirs (<see cref="Grips.ShapeFrame"/>).</summary>
    public static async Task FillFramesAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var empty = await db.HoldProductModels.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.FrameId == Guid.Empty).Select(m => new { m.Id, m.Sha256 }).ToListAsync(ct);
        foreach (var row in empty.Where(r => r.Sha256.Length >= 16))
        {
            var frame = Grips.ShapeFrame.Of(row.Sha256);
            await db.HoldProductModels.IgnoreQueryFilters().Where(m => m.Id == row.Id && m.FrameId == Guid.Empty)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.FrameId, frame), ct);
        }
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

    /// <summary>
    /// Moves or removes shapes left on a merged product, as a version from before shapes leaves them after a way back.
    /// </summary>
    public static async Task RepairMergedAsync(BlocwerkDbContext db, ILogger logger, CancellationToken ct)
    {
        var left = await db.HoldProducts
            .Where(p => p.MergedIntoId != null && db.HoldProductModels.Any(m => m.ProductId == p.Id))
            .ToListAsync(ct);
        foreach (var from in left)
        {
            await HoldProductFeed.RunAsync(db, async () =>
            {
                await HoldProductLocks.ProductsAsync(db, [from.Id, from.MergedIntoId!.Value]);
                var into = await db.HoldProducts.SingleAsync(p => p.Id == from.MergedIntoId, ct);
                var moves = await HoldModelMoves.BeforeAsync(db, from, into);
                await moves.MoveAsync(db, into);
                return (true, (IReadOnlyCollection<Guid>)await HoldProductQueries.WallsShowingAsync(db, [into.Id]));
            }, logger);
        }
    }

    private static Task<List<string>> NamesAsync(BlocwerkDbContext db, IReadOnlyCollection<Guid> productIds) =>
        db.HoldProductModels.IgnoreQueryFilters().Where(m => productIds.Contains(m.ProductId)).Select(m => m.FileName).ToListAsync();
}
