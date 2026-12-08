// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Health;

/// <summary>Deletes what came from Apple Health; what the climber typed or rated here stays.</summary>
internal static class HealthDataRemoval
{
    public static Task RemoveAllAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct = default) =>
        RemoveAsync(db.Activities.Where(a => a.UserId == userId), ct);

    /// <summary>
    /// Before a merge: the source's Health times that overlap one of the target's would count one workout twice in the
    /// merged account, so the target's stay and the source's go, with their Health rating.
    /// </summary>
    public static async Task RemoveOverlapsAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId, CancellationToken ct = default)
    {
        // Ids first: clearing the times would take the activity out of an overlap filter before its rating goes.
        var overlapping = await db.Activities
            .Where(a => a.UserId == sourceUserId && a.HealthStart != null
                && db.Activities.Any(t => t.UserId == targetUserId && t.HealthStart < a.HealthEnd && t.HealthEnd > a.HealthStart))
            .Select(a => a.Id)
            .ToListAsync(ct);
        if (overlapping.Count > 0)
        {
            await RemoveAsync(db.Activities.Where(a => overlapping.Contains(a.Id)), ct);
        }
    }

    public static async Task RemoveAsync(IQueryable<Activity> activities, CancellationToken ct = default)
    {
        await activities.Where(a => a.HealthStart != null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(a => a.HealthStart, (DateTimeOffset?)null)
                    .SetProperty(a => a.HealthEnd, (DateTimeOffset?)null)
                    .SetProperty(a => a.Revision, a => a.Revision + 1),
                ct);
        await activities.Where(a => a.EffortSource == ActivityEffortSource.Health)
            .ExecuteUpdateAsync(
                s => s.SetProperty(a => a.Effort, (int?)null)
                    .SetProperty(a => a.EffortSource, (ActivityEffortSource?)null)
                    .SetProperty(a => a.Revision, a => a.Revision + 1),
                ct);
    }
}
