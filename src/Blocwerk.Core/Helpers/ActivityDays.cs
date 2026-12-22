// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Helpers;

/// <summary>
/// The calendar day some activities belong to: the day of their start on the person's calendar. An activity that holds
/// nothing but climbs with a mere date (imported, or logged at a picked time) has that date, whatever the zone: there is no
/// moment to convert, and what is stored as one would move it to the day before, west of UTC. An old climb of which it is
/// not known how its time was meant (<see cref="Attempt.TimeIsWallClock"/> null) counts as dated.
/// </summary>
internal sealed class ActivityDays
{
    private readonly Dictionary<Guid, DateOnly> dated;
    private readonly HashSet<Guid> withoutTime;
    private readonly Dictionary<Guid, TimeOnly> picked;
    private readonly TimeZoneInfo zone;

    private ActivityDays(Dictionary<Guid, DateOnly> dated, HashSet<Guid> withoutTime, Dictionary<Guid, TimeOnly> picked, TimeZoneInfo zone)
    {
        this.dated = dated;
        this.withoutTime = withoutTime;
        this.picked = picked;
        this.zone = zone;
    }

    public static async Task<ActivityDays> LoadAsync(BlocwerkDbContext db, List<Guid> ids, TimeZoneInfo zone, CancellationToken ct = default)
    {
        var attempts = await db.Attempts.AsNoTracking()
            .Where(a => a.ActivityId != null && ids.Contains(a.ActivityId.Value))
            .Select(a => new { Id = a.ActivityId!.Value, a.Timestamp, a.TimeIsWallClock })
            .ToListAsync(ct);
        var imports = await db.ExternalAscents.AsNoTracking()
            .Where(a => a.ActivityId != null && ids.Contains(a.ActivityId.Value))
            .Select(a => new { Id = a.ActivityId!.Value, a.LoggedAt })
            .ToListAsync(ct);

        var moments = attempts.Where(a => a.TimeIsWallClock == false).Select(a => a.Id).ToHashSet();
        moments.UnionWith(await db.GymAscents.Where(a => a.ActivityId != null && ids.Contains(a.ActivityId.Value)).Select(a => a.ActivityId!.Value).ToListAsync(ct));
        moments.UnionWith(await db.HangboardSessions.Where(h => h.ActivityId != null && ids.Contains(h.ActivityId.Value)).Select(h => h.ActivityId!.Value).ToListAsync(ct));
        moments.UnionWith(await db.PullupSessions.Where(p => p.ActivityId != null && ids.Contains(p.ActivityId.Value)).Select(p => p.ActivityId!.Value).ToListAsync(ct));

        var dated = attempts.Select(a => (a.Id, Day: DateOnly.FromDateTime(a.Timestamp.UtcDateTime)))
            .Concat(imports.Select(i => (i.Id, Day: PersonDay.OfImport(i.LoggedAt))))
            .Where(d => !moments.Contains(d.Id))
            .GroupBy(d => d.Id)
            .ToDictionary(g => g.Key, g => g.Min(d => d.Day));

        // One old tap among them is enough for a time.
        var tapped = attempts.Where(a => a.TimeIsWallClock is null && !IsFromOldPicker(a.Timestamp)).Select(a => a.Id).ToHashSet();
        var withoutTime = dated.Keys.Where(id => !tapped.Contains(id)).ToHashSet();
        var picked = attempts.Where(a => a.TimeIsWallClock is true && withoutTime.Contains(a.Id))
            .GroupBy(a => a.Id)
            .ToDictionary(g => g.Key, g => TimeOnly.FromDateTime(g.Min(a => a.Timestamp).UtcDateTime));
        return new ActivityDays(dated, withoutTime, picked, zone);
    }

    /// <summary>The day of <paramref name="activity"/>, one of those loaded.</summary>
    /// <param name="activity">The activity.</param>
    /// <returns>Its day.</returns>
    public DateOnly Of(Activity activity) => dated.TryGetValue(activity.Id, out var day) ? day : PersonDay.Of(activity.StartedAt, zone);

    /// <summary>
    /// The time the person picked for the first climb of <paramref name="activity"/>, one of those loaded, when it holds no
    /// tap. To be shown as it is: before 1.8 the activity's own start was that time taken for UTC.
    /// </summary>
    /// <param name="activity">The activity.</param>
    /// <returns>The time, or null.</returns>
    public TimeOnly? PickedStart(Activity activity) =>
        !HasStartTime(activity) && picked.TryGetValue(activity.Id, out var time) ? time : null;

    /// <summary>Whether the start of <paramref name="activity"/>, one of those loaded, is a moment, not only a date or a picked time.</summary>
    /// <param name="activity">The activity.</param>
    /// <returns>False when no moment is known of it.</returns>
    public bool HasStartTime(Activity activity) =>
        !withoutTime.Contains(activity.Id) || ActivityTimes.Of(activity).Source != ActivityTimeSource.Events;

    // Before Attempt.TimeIsWallClock, a picked climb was stored like a tap. The date picker knows whole minutes only; a tap
    // has its milliseconds.
    private static bool IsFromOldPicker(DateTimeOffset stored) => stored.Ticks % TimeSpan.TicksPerMinute == 0;
}
