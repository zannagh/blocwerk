// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Helpers;

/// <summary>Activities whose last logged item has just gone: they would show a day with nothing in it.</summary>
internal static class EmptiedActivities
{
    /// <summary>Removes those of the given activities that hold nothing any more. One the person timed or rated stays.</summary>
    /// <param name="db">The context; what emptied them is saved already.</param>
    /// <param name="activityIds">The activities to look at.</param>
    /// <returns>When it is saved.</returns>
    public static async Task RemoveAsync(BlocwerkDbContext db, IReadOnlyCollection<Guid> activityIds)
    {
        var emptied = await db.Activities
            .Where(x => activityIds.Contains(x.Id)
                && x.DurationMinutes == null && x.TimedStart == null && x.HealthStart == null && x.Effort == null && x.SessionRating == null
                && !db.Attempts.Any(a => a.ActivityId == x.Id)
                && !db.HangboardSessions.Any(h => h.ActivityId == x.Id)
                && !db.PullupSessions.Any(p => p.ActivityId == x.Id)
                && !db.ExternalAscents.Any(e => e.ActivityId == x.Id)
                && !db.GymAscents.Any(g => g.ActivityId == x.Id)
                && !db.ClimbingSessions.Any(c => c.ActivityId == x.Id))
            .ToListAsync();
        db.Activities.RemoveRange(emptied);
        await db.SaveChangesAsync();
    }
}
