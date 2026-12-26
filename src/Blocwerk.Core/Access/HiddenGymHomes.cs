// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Access;

/// <summary>A hidden gym stops being home for everybody with no role in it, app admins included.</summary>
internal static class HiddenGymHomes
{
    /// <summary>
    /// Clears the gym as home where that holds, and tells each person's own devices. A gym that is not hidden is left as it is.
    /// </summary>
    /// <param name="db">The caller's context, after the change is saved.</param>
    /// <param name="gymId">The gym.</param>
    /// <param name="logger">Logs a failed feed append.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many people lost their home.</returns>
    public static Task<int> ClearAsync(BlocwerkDbContext db, Guid gymId, ILogger logger, CancellationToken ct)
    {
        var climbers = db.Users.IgnoreQueryFilters()
            .Where(u => u.HomeGymId == gymId)
            .Where(u => db.Gyms.IgnoreQueryFilters().Any(g => g.Id == gymId && g.IsHidden))
            .Where(u => !db.GymMembers.IgnoreQueryFilters().Any(m => m.GymId == gymId && m.UserId == u.Id));
        return FeedBulkWrite.RunAsync(
            db,
            "HiddenGymHomes.Clear",
            () => climbers.Select(u => u.Id).ToListAsync(ct),
            () => climbers.ExecuteUpdateAsync(s => s.SetProperty(u => u.HomeGymId, (Guid?)null), ct),
            (people, _) => people.Select(FeedBulkRows.OwnProfile),
            logger,
            ct);
    }
}
