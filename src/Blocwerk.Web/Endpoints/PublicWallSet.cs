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
/// <param name="logger">Logs a refresh that failed.</param>
public sealed class PublicWallSet(TimeSpan refresh, ILogger<PublicWallSet>? logger = null)
{
    /// <summary>The default refresh interval.</summary>
    public static readonly TimeSpan DefaultRefresh = TimeSpan.FromSeconds(5);

    /// <summary>The longest one refresh may take.</summary>
    public static readonly TimeSpan RefreshTimeout = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim refreshing = new(1, 1);
    private IReadOnlySet<Guid> ids = new HashSet<Guid>();
    private IReadOnlySet<Guid> demos = new HashSet<Guid>();
    private long? refreshedAt;
    private volatile bool hasListedWalls;

    /// <summary>Gets a value indicating whether the last refresh found a non-demo wall.</summary>
    public bool HasListedWalls => hasListedWalls;

    /// <summary>Gets how old the set may be.</summary>
    public TimeSpan Refresh { get; } = refresh;

    /// <summary>True when <paramref name="wallId"/> is public now, as of the last refresh.</summary>
    /// <param name="publicReads">Makes the public-only context the set is read on.</param>
    /// <param name="wallId">The wall.</param>
    /// <returns>Whether the wall is in the set; null while no refresh has ever succeeded (not known).</returns>
    public async Task<bool?> ContainsAsync(PublicOnlyDbContextFactory publicReads, Guid wallId)
    {
        await RefreshAsync(publicReads);
        return refreshedAt is null ? null : ids.Contains(wallId);
    }

    /// <summary>True when <paramref name="wallId"/> is public now and not the demo, whose share link stays as it is.</summary>
    /// <param name="publicReads">Makes the public-only context the set is read on.</param>
    /// <param name="wallId">The wall.</param>
    /// <returns>Whether its share link leads to the public page; false while that is not known.</returns>
    public async Task<bool> TakesShareLinksAsync(PublicOnlyDbContextFactory publicReads, Guid wallId) =>
        await ContainsAsync(publicReads, wallId) is true && !demos.Contains(wallId);

    internal async Task RefreshAsync(PublicOnlyDbContextFactory publicReads)
    {
        // The refresh is shared, so it runs on a token of its own: a caller that gives up (an aborted request) does not
        // cancel it and leave the set stale for everybody. A refresh that takes too long keeps the set as it was, and the
        // next caller tries again.
        if (IsStale() && await refreshing.WaitAsync(0, CancellationToken.None))
        {
            try
            {
                if (IsStale())
                {
                    using var timeout = new CancellationTokenSource(RefreshTimeout);
                    await using var db = publicReads.CreateDbContext();
                    var current = await db.Walls.OnlyPublic().AsNoTracking()
                        .Select(w => new { w.Id, w.IsDemo }).ToListAsync(timeout.Token);
                    demos = current.Where(w => w.IsDemo).Select(w => w.Id).ToHashSet();
                    ids = current.Select(w => w.Id).ToHashSet();
                    hasListedWalls = current.Any(w => !w.IsDemo);
                    refreshedAt = Environment.TickCount64;
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException or System.Data.Common.DbException)
            {
                // Kept as it was; the next caller refreshes.
                logger?.LogWarning(ex, "The set of public walls could not be refreshed; it is kept as it was");
            }
            finally
            {
                refreshing.Release();
            }
        }
    }

    // Callers that find the set stale while another refreshes it use the set as it is.
    private bool IsStale() => refreshedAt is not { } at || Environment.TickCount64 - at >= (long)Refresh.TotalMilliseconds;
}
