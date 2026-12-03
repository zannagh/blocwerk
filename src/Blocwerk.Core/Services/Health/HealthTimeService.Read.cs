// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Health;

public sealed partial class HealthTimeService
{
    internal const int PageSize = 1000;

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
            var counts = await ActivityItemCounts.LoadAsync(db, activities.Select(a => a.Id).ToList(), ct);
            var items = activities.Select(a => new HealthSyncActivity(
                a, ActivityDuration.Minutes(a), counts.Boulders(a.Id), counts.Hangboard(a.Id), counts.Pullups(a.Id)));
            return new HealthSyncPage(items.ToList(), found.Count <= PageSize);
        }
    }
}
