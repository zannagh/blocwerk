// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// A shared product shows on every wall where a live hold is it, and no feed mapper watches the product tables: a change
/// is saved in one transaction with a <c>wall.resync</c> for each of those walls, so their holds documents are rebuilt.
/// Product edits are rare, so the plain resync every client already handles is enough.
/// </summary>
internal static class HoldProductFeed
{
    public const string Reason = "hold-product";

    /// <summary>Runs <paramref name="save"/> and appends a resync for every wall showing one of <paramref name="productIds"/>.</summary>
    public static Task SaveWithResyncAsync(
        BlocwerkDbContext db, IReadOnlyCollection<Guid> productIds, Func<Task> save, ILogger logger) =>
        RunAsync(db, async () =>
        {
            var walls = await HoldProductQueries.WallsShowingAsync(db, productIds);
            await save();
            return (true, walls);
        }, logger);

    /// <summary>
    /// Points every hold that is product <paramref name="fromId"/> at <paramref name="intoId"/>, counting its revision up.
    /// A bulk write past the feed interceptor: it runs inside <see cref="RunAsync{T}"/>, whose resync rows (every wall
    /// showing either product, read before the write) cover it, in the same transaction.
    /// </summary>
    public static Task<int> RepointHoldsAsync(BlocwerkDbContext db, Guid fromId, Guid intoId) =>
        db.Holds.Where(h => h.HoldProductId == fromId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(h => h.HoldProductId, intoId)
                .SetProperty(h => h.Revision, h => h.Revision + 1));

    /// <summary>Gives a wall's holds of a product that name set member <paramref name="from"/> the member <paramref name="to"/>, like <see cref="RepointHoldsAsync"/>.</summary>
    public static Task<int> RenameSetAsync(BlocwerkDbContext db, Guid wallId, Guid productId, Guid from, Guid? to) =>
        db.Holds.Where(h => h.WallId == wallId && h.HoldProductId == productId && h.SetMemberId == from)
            .ExecuteUpdateAsync(s => s
                .SetProperty(h => h.SetMemberId, to)
                .SetProperty(h => h.Revision, h => h.Revision + 1));

    /// <summary>
    /// Runs <paramref name="change"/> in one transaction (its locks, checks and writes) and appends a resync for every
    /// wall it names; they commit together.
    /// </summary>
    public static async Task<T> RunAsync<T>(
        BlocwerkDbContext db, Func<Task<(T Result, IReadOnlyCollection<Guid> Walls)>> change, ILogger logger)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var (result, walls) = await change();
        await FeedBulkWrite.AppendAsync(db, Reason, FeedBulkRows.Resyncs(walls, Reason), logger);
        await transaction.CommitAsync();
        return result;
    }
}
