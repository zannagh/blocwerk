// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Feed;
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
    public static async Task SaveWithResyncAsync(
        BlocwerkDbContext db, IReadOnlyCollection<Guid> productIds, Func<Task> save, ILogger logger)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var walls = await HoldProductQueries.WallsShowingAsync(db, productIds);
        await save();
        await FeedBulkWrite.AppendAsync(db, Reason, FeedBulkRows.Resyncs(walls, Reason), logger);
        await transaction.CommitAsync();
    }
}
