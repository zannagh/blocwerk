// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Access;

/// <summary>
/// A public wall may be the home wall of somebody who is not on it. When it stops being public, it stops being their home.
/// </summary>
internal static class VisitorHomes
{
    /// <summary>
    /// Takes the walls that are no longer public, by their own flag or through their gym, from the people who had one as
    /// their home and can no longer read it: everybody but its owner, its members and its gym's maintainers. Their own
    /// devices hear of it.
    /// </summary>
    /// <param name="db">The caller's context, after the change was saved; the filters are ignored.</param>
    /// <param name="wallIds">The walls whose access changed; one that is still public is left alone.</param>
    /// <param name="logger">Logs a failed feed append.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many people lost their home wall.</returns>
    public static async Task<int> ClearAsync(BlocwerkDbContext db, IReadOnlyCollection<Guid> wallIds, ILogger logger, CancellationToken ct)
    {
        var open = await db.Walls.IgnoreQueryFilters().MadePublic().Where(w => wallIds.Contains(w.Id)).Select(w => w.Id).ToListAsync(ct);
        var closed = wallIds.Except(open).ToList();
        if (closed.Count == 0)
        {
            return 0;
        }

        var visitors = db.Users.IgnoreQueryFilters()
            .Where(u => u.HomeWallId != null && closed.Contains(u.HomeWallId.Value))
            .Where(u => !db.WallMembers.Any(m => m.WallId == u.HomeWallId && m.UserId == u.Id))
            .Where(u => !db.Walls.Any(w => w.Id == u.HomeWallId
                && (w.OwnerId == u.Id || db.GymMembers.Any(g => g.GymId == w.GymId && g.UserId == u.Id))));
        return await FeedBulkWrite.RunAsync(
            db,
            "VisitorHomes.Clear",
            () => visitors.Select(u => u.Id).ToListAsync(ct),
            () => visitors.ExecuteUpdateAsync(s => s.SetProperty(u => u.HomeWallId, (Guid?)null), ct),
            (people, _) => people.Select(FeedBulkRows.OwnProfile),
            logger,
            ct);
    }
}
