// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Feed;
using Blocwerk.Web.State;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A feed whose row reads a test can hold back, so it decides when the hub sees a committed row. Cursor reads pass
/// through: a load made while the reads are paused still takes its <c>CursorAtLoad</c>.
/// </summary>
internal sealed class PausableWallFeed(IWallFeed inner) : IWallFeed
{
    private readonly SemaphoreSlim reads = new(1, 1);

    /// <summary>Waits for a read in progress to end and holds back every later one until the result is disposed.</summary>
    public async Task<IDisposable> PauseReadsAsync()
    {
        await reads.WaitAsync();
        return new CallbackDisposable(() => reads.Release());
    }

    public Task<Guid> InitializeAsync(CancellationToken cancellationToken = default) => inner.InitializeAsync(cancellationToken);

    public Task<FeedCursor> CurrentAsync(CancellationToken cancellationToken = default) => inner.CurrentAsync(cancellationToken);

    public async Task<FeedPage> ReadAsync(FeedFilter filter, FeedCursor after, int limit, CancellationToken cancellationToken = default)
    {
        await reads.WaitAsync(cancellationToken);
        try
        {
            return await inner.ReadAsync(filter, after, limit, cancellationToken);
        }
        finally
        {
            reads.Release();
        }
    }

    public Task<long?> AppendAsync(BlocwerkDbContext db, WallChange row, CancellationToken cancellationToken = default) =>
        inner.AppendAsync(db, row, cancellationToken);
}
