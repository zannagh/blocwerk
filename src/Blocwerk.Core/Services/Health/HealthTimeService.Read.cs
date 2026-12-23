// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Health;

public sealed partial class HealthTimeService
{
    internal const int PageSize = 1000;

    public async Task<HealthUse?> GetUseAsync(CancellationToken ct = default)
    {
        var (db, userId) = await OpenAsync();
        await using (db)
        {
            if (await ReadOptInAsync(db, userId, ct) is not { } since)
            {
                return null;
            }

            var used = await db.Activities.CountAsync(
                a => a.UserId == userId && (a.HealthStart != null || (a.Effort != null && a.EffortSource == ActivityEffortSource.Health)), ct);
            var ratings = await db.Users.Where(u => u.Id == userId).Select(u => u.HealthRatingsCountSince).SingleAsync(ct);
            return new HealthUse(since, used, ratings);
        }
    }

    public async Task<HealthSyncPage> GetActivitiesAsync(DateTimeOffset since, CancellationToken ct = default)
    {
        var from = since.ToUniversalTime();
        var (db, userId) = await OpenAsync();
        await using (db)
        {
            var found = await db.Activities.AsNoTracking()
                .Where(a => a.UserId == userId && a.StartedAt >= from)
                .OrderByDescending(a => a.StartedAt)
                .Take(PageSize + 1)
                .ToListAsync(ct);
            var activities = found.Take(PageSize).ToList();
            var ids = activities.Select(a => a.Id).ToList();
            var counts = await ActivityItemCounts.LoadAsync(db, ids, ct);
            var ends = (await db.ClimbingSessions
                .Where(s => s.UserId == userId && s.ActivityId != null && ids.Contains(s.ActivityId.Value))
                .OrderBy(s => s.StartedAt)
                .Select(s => new { s.ActivityId, s.EndedFrom })
                .ToListAsync(ct)).ToLookup(s => s.ActivityId!.Value, s => s.EndedFrom);
            var items = activities.Select(a => new HealthSyncActivity(
                a,
                ActivityDuration.Minutes(a),
                counts.Boulders(a.Id),
                counts.Hangboard(a.Id),
                counts.Pullups(a.Id),
                counts.Attempts(a.Id),
                ends[a.Id].ToList()));
            return new HealthSyncPage(items.ToList(), found.Count <= PageSize);
        }
    }
}
