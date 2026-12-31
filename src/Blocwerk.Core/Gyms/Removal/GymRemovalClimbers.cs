// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Removal;

/// <summary>
/// The people a deleted gym's boulders meant something to: each is told to reload what is theirs. The feed rows of the
/// sections go, the climbers' own among them (tick.mine and the like), and a row kept with a section that is gone would
/// reach nobody.
/// </summary>
internal static class GymRemovalClimbers
{
    /// <summary>Reads who climbed, marked or rated there, before any of it is deleted. Saved with the gym.</summary>
    public static async Task TellAsync(BlocwerkDbContext db, IReadOnlyList<Guid> sectionIds, CancellationToken ct)
    {
        var boulders = db.Boulders.IgnoreQueryFilters().Where(b => sectionIds.Contains(b.WallId)).Select(b => b.Id);
        var people = await db.Attempts.IgnoreQueryFilters().Where(a => boulders.Contains(a.BoulderId)).Select(a => a.UserId)
            .Union(db.BoulderFavorites.IgnoreQueryFilters().Where(f => boulders.Contains(f.BoulderId)).Select(f => f.UserId))
            .Union(db.BoulderProjects.IgnoreQueryFilters().Where(p => boulders.Contains(p.BoulderId)).Select(p => p.UserId))
            .Union(db.BoulderRatings.IgnoreQueryFilters().Where(r => boulders.Contains(r.BoulderId)).Select(r => r.UserId))
            .Union(db.WallChanges.IgnoreQueryFilters()
                .Where(x => x.WallId != null && sectionIds.Contains(x.WallId.Value) && x.AudienceUserId != null)
                .Select(x => x.AudienceUserId!.Value))
            .ToListAsync(ct);
        db.WallChanges.AddRange(people.Where(id => id != GhostUser.Id).Select(FeedBulkRows.UserResync));
    }
}
