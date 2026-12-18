// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The ids of the walls that are public now (flagged, not in update mode, the instance switch on), held in memory and
/// shared by every caller. One small query refreshes it, at most once per <see cref="Refresh"/>; a wall id that is not in
/// it costs nothing and is not public. A wall made private, or put in update mode, leaves it within that interval.
/// </summary>
/// <param name="refresh">How old the set may be before the next caller refreshes it.</param>
internal sealed class PublicWallSet(TimeSpan refresh)
{
    /// <summary>The default refresh interval.</summary>
    public static readonly TimeSpan DefaultRefresh = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim refreshing = new(1, 1);
    private IReadOnlySet<Guid> ids = new HashSet<Guid>();
    private long? refreshedAt;

    /// <summary>Gets how old the set may be.</summary>
    public TimeSpan Refresh { get; } = refresh;

    /// <summary>True when <paramref name="wallId"/> is public now, as of the last refresh.</summary>
    /// <param name="publicReads">Makes the public-only context the set is read on.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whether the wall is in the set.</returns>
    public async Task<bool> ContainsAsync(PublicOnlyDbContextFactory publicReads, Guid wallId, CancellationToken ct)
    {
        if (IsStale() && await refreshing.WaitAsync(0, ct))
        {
            try
            {
                if (IsStale())
                {
                    await using var db = publicReads.CreateDbContext();
                    ids = (await db.Walls.OnlyPublic().AsNoTracking().Select(w => w.Id).ToListAsync(ct)).ToHashSet();
                    refreshedAt = Environment.TickCount64;
                }
            }
            finally
            {
                refreshing.Release();
            }
        }

        return ids.Contains(wallId);
    }

    // Callers that find the set stale while another refreshes it use the set as it is.
    private bool IsStale() => refreshedAt is not { } at || Environment.TickCount64 - at >= (long)Refresh.TotalMilliseconds;
}
