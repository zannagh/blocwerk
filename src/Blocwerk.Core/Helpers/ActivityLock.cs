// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Helpers;

/// <summary>Takes an activity's row for the open transaction, so what is in the activity cannot change meanwhile.</summary>
internal static class ActivityLock
{
    // FOR UPDATE, not a plain update's lock: only it makes a row that is being logged into this activity (which locks it
    // FOR KEY SHARE through the foreign key) either finish first or wait. SQLite (tests) has one writer at a time and no
    // such clause.

    /// <summary>Waits for the activity and reads it. Call inside a transaction, before reading what is in the activity.</summary>
    /// <param name="db">The context, with a transaction open.</param>
    /// <param name="activityId">The activity.</param>
    /// <param name="userId">Whose it has to be.</param>
    /// <param name="ct">Cancels the wait.</param>
    /// <returns>The tracked activity; null when it is gone or somebody else's.</returns>
    public static async Task<Activity?> OwnAsync(BlocwerkDbContext db, Guid activityId, Guid userId, CancellationToken ct = default)
    {
        var own = db.Database.IsNpgsql()
            ? db.Activities.FromSqlInterpolated(
                $"SELECT * FROM \"Activities\" WHERE \"Id\" = {activityId} AND \"UserId\" = {userId} FOR UPDATE")
            : db.Activities.Where(a => a.Id == activityId && a.UserId == userId);
        return (await own.ToListAsync(ct)).SingleOrDefault();
    }
}
