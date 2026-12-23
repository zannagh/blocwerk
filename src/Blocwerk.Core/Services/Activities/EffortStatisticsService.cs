// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Activities;

/// <inheritdoc cref="IEffortStatisticsService"/>
public sealed class EffortStatisticsService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    TimeProvider? clock = null,
    IKioskContext? kiosk = null) : IEffortStatisticsService
{
    /// <inheritdoc/>
    public async Task<EffortStatistics> GetAsync(CancellationToken ct = default)
    {
        if (kiosk is { IsKiosk: true })
        {
            throw new InvalidOperationException("Effort statistics are shown on your own device, not on a wall tablet.");
        }

        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;

        // Not from the user cached for this page: another page or phone may have taken the yes back since.
        var withHealth = await db.Users.AnyAsync(u => u.Id == user.Id && u.HealthSyncSince != null && u.HealthRatingsCountSince != null, ct);
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var cutoff = now.AddDays(-user.ProgressionWindowDays);
        var activities = await db.Activities.AsNoTracking().Where(a => a.UserId == user.Id && a.StartedAt >= cutoff).ToListAsync(ct);
        var zone = PersonDay.Zone(user.TimeZoneId);
        var days = await ActivityDays.LoadAsync(db, activities.Select(a => a.Id).ToList(), zone, ct);
        var entries = activities.Select(a => new Entry(days.Of(a), ActivityDuration.Minutes(a), Counted(a, withHealth))).ToList();

        var periods = ProgressionPeriods.Enumerate(user.ProgressionGroupBy, PersonDay.Of(cutoff, zone), PersonDay.Of(now, zone))
            .Select(p =>
            {
                var own = entries.Where(e => e.Day >= p.Start && e.Day <= p.End).ToList();
                return new EffortPeriod(p.Start, p.End, p.Label, Average(own), Load(own), Rated(own), own.Count);
            })
            .ToList();
        var leftOut = withHealth ? 0 : activities.Count(IsFromHealth);
        return new EffortStatistics(
            user.ProgressionWindowDays, user.ProgressionGroupBy, Average(entries), Load(entries), Rated(entries), entries.Count, leftOut, periods);
    }

    private static bool IsFromHealth(Activity activity) =>
        activity is { Effort: not null, EffortSource: ActivityEffortSource.Health };

    private static int? Counted(Activity activity, bool withHealth) =>
        withHealth || !IsFromHealth(activity) ? activity.Effort : null;

    private static int Rated(List<Entry> entries) => entries.Count(e => e.Effort is not null);

    private static double? Average(List<Entry> entries) => entries.Average(e => e.Effort);

    private static int? Load(List<Entry> entries) =>
        Rated(entries) == 0 ? null : entries.Sum(e => e.Effort * e.Minutes);

    private sealed record Entry(DateOnly Day, int Minutes, int? Effort);
}
