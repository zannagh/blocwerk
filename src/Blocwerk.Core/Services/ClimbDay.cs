// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>
/// The day a climb happened, to show beside its activity row. One of the two is set: <see cref="Picked"/> for a climb
/// logged at a picked date (<see cref="Attempt.TimeIsWallClock"/>), a calendar day that is the same for every viewer;
/// <see cref="Instant"/> for a tap, a moment each viewer reads in their own time zone.
/// </summary>
/// <param name="Picked">The day the climber picked.</param>
/// <param name="Instant">The moment of the tap.</param>
public readonly record struct ClimbDay(DateOnly? Picked, DateTimeOffset? Instant)
{
    // Every time zone's midnight falls on a quarter hour of UTC.
    private static readonly long QuarterHour = TimeSpan.FromMinutes(15).Ticks;

    /// <summary>
    /// The day to show for <paramref name="entry"/>, or null: no attempt was read with it (not an attempt's row, an old
    /// row without a link, or a reader the date is not for), or the row's own time already gives the day.
    /// </summary>
    public static ClimbDay? Of(ActivityLogEntry entry)
    {
        if (entry.Type != Enums.ActivityType.AttemptLogged || entry.Attempt is not { } attempt)
        {
            return null;
        }

        var day = DateOnly.FromDateTime(attempt.Timestamp.UtcDateTime);
        return attempt.TimeIsWallClock switch
        {
            true => new ClimbDay(day, null),
            false when SameDayEverywhere(attempt.Timestamp, entry.Timestamp) => null,
            false => new ClimbDay(null, attempt.Timestamp),
            // Preserve the label older rows had before the time convention was stored.
            null when day != DateOnly.FromDateTime(entry.Timestamp.UtcDateTime) => new ClimbDay(day, null),
            _ => null,
        };
    }

    /// <summary>Whether no time zone has a midnight between the two moments.</summary>
    private static bool SameDayEverywhere(DateTimeOffset climbed, DateTimeOffset logged) =>
        climbed.UtcTicks / QuarterHour == logged.UtcTicks / QuarterHour;
}
