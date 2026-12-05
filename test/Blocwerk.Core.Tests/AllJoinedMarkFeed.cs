// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Feed;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A feed whose marks (one per document build) are handed out only once every expected caller waits on the build in flight:
/// a build never lands while a caller is between its freshness check and joining the build, so the count of builds does
/// not depend on how fast the machine runs the callers.
/// </summary>
internal sealed class AllJoinedMarkFeed(IWallFeed inner, Func<bool> allJoined) : IWallFeed
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);
    private int marks;

    /// <summary>Gets how many marks were handed out: one per document build.</summary>
    public int Marks => Volatile.Read(ref marks);

    public Task<Guid> InitializeAsync(CancellationToken cancellationToken = default) => inner.InitializeAsync(cancellationToken);

    public async Task<FeedCursor> CurrentAsync(CancellationToken cancellationToken = default)
    {
        var until = DateTime.UtcNow + Deadline;
        while (!allJoined())
        {
            if (DateTime.UtcNow > until)
            {
                throw new TimeoutException("Not every caller joined the build in flight within 30 s.");
            }

            await Task.Delay(5, cancellationToken);
        }

        Interlocked.Increment(ref marks);
        return await inner.CurrentAsync(cancellationToken);
    }

    public Task<FeedPage> ReadAsync(FeedFilter filter, FeedCursor after, int limit, CancellationToken cancellationToken = default) =>
        inner.ReadAsync(filter, after, limit, cancellationToken);

    public Task<long?> AppendAsync(BlocwerkDbContext db, WallChange row, CancellationToken cancellationToken = default) =>
        inner.AppendAsync(db, row, cancellationToken);
}
