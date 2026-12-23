// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Helpers;

/// <summary>
/// Which day an instant falls on for a person, and when that day starts and ends. A day can last 23 or 25 hours, so its
/// end is the next day's start and never 24 hours later.
/// </summary>
public static class PersonDay
{
    /// <summary>The longest zone name accepted; the longest real one has about 30 characters.</summary>
    public const int MaxZoneIdLength = 64;

    /// <summary>Whether <paramref name="zoneId"/> is a zone name as browsers and phones report it ("Europe/Berlin").</summary>
    /// <param name="zoneId">The name.</param>
    /// <returns>False for an unknown name and for a Windows one.</returns>
    public static bool IsZone(string? zoneId) =>
        zoneId is { Length: > 0 and <= MaxZoneIdLength }
        && TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone)
        && zone.HasIanaId;

    /// <summary>The zone of a stored name.</summary>
    /// <param name="zoneId">The name, or null when the person's zone is not known.</param>
    /// <returns>UTC for null, and for a name this server does not know (any more).</returns>
    public static TimeZoneInfo Zone(string? zoneId) =>
        IsZone(zoneId) ? TimeZoneInfo.FindSystemTimeZoneById(zoneId!) : TimeZoneInfo.Utc;

    /// <summary>The day <paramref name="instant"/> falls on.</summary>
    /// <param name="instant">A real instant, not a picked clock time stored at offset zero.</param>
    /// <param name="zone">The person's zone.</param>
    /// <returns>The day on the person's calendar.</returns>
    public static DateOnly Of(DateTimeOffset instant, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);

    /// <summary>
    /// The day of an imported climb, the same in every zone. An import knows a date only. It comes as midnight, in UTC or at
    /// the climber's place (in Berlin 22:00 or 23:00 UTC of the day before), so the nearest UTC midnight says which day.
    /// </summary>
    /// <param name="loggedAt">What is stored for it.</param>
    /// <returns>The day it was climbed.</returns>
    public static DateOnly OfImport(DateTimeOffset loggedAt) => DateOnly.FromDateTime(loggedAt.UtcDateTime.AddHours(12));

    /// <summary>The first instant of <paramref name="day"/>.</summary>
    /// <param name="day">The day.</param>
    /// <param name="zone">The person's zone.</param>
    /// <returns>Midnight there, at offset zero. Where the clocks skip midnight, the moment they change; where it comes twice, the first.</returns>
    public static DateTimeOffset Start(DateOnly day, TimeZoneInfo zone) => At(day.ToDateTime(TimeOnly.MinValue), zone);

    /// <summary>The first instant after <paramref name="day"/>.</summary>
    /// <param name="day">The day.</param>
    /// <param name="zone">The person's zone.</param>
    /// <returns>The start of the next day.</returns>
    public static DateTimeOffset End(DateOnly day, TimeZoneInfo zone) => Start(day.AddDays(1), zone);

    /// <summary>The instant at which the person's clock shows <paramref name="clockTime"/>.</summary>
    /// <param name="clockTime">A date and time as somebody picks them, in no zone.</param>
    /// <param name="zone">The person's zone.</param>
    /// <returns>The instant, at offset zero. A time the clocks skip is moved on by as much as they are; of one that comes twice, the first.</returns>
    public static DateTimeOffset At(DateTime clockTime, TimeZoneInfo zone)
    {
        var clock = DateTime.SpecifyKind(clockTime, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(clock))
        {
            // The offset from before the change turns a skipped midnight into the very moment of the change.
            return new DateTimeOffset(clock, zone.GetUtcOffset(clock.AddHours(-3))).ToUniversalTime();
        }

        var offset = zone.IsAmbiguousTime(clock) ? zone.GetAmbiguousTimeOffsets(clock).Max() : zone.GetUtcOffset(clock);
        return new DateTimeOffset(clock, offset).ToUniversalTime();
    }

    /// <summary>
    /// Whether what is stored of a climb is the moment of a tap, not a picked clock time. An old row does not say
    /// (null): the date picker knew whole minutes only, and a tap has its milliseconds.
    /// </summary>
    /// <param name="stored">Its <see cref="Attempt.Timestamp"/>.</param>
    /// <param name="timeIsWallClock">Its <see cref="Attempt.TimeIsWallClock"/>.</param>
    /// <returns>True for a tap.</returns>
    public static bool IsTap(DateTimeOffset stored, bool? timeIsWallClock) =>
        !(timeIsWallClock ?? stored.Ticks % TimeSpan.TicksPerMinute == 0);

    /// <summary>When a climb was, from what is stored of it.</summary>
    /// <param name="stored">Its <see cref="Attempt.Timestamp"/>.</param>
    /// <param name="timeIsWallClock">Its <see cref="Attempt.TimeIsWallClock"/>. For an old row (null) see <see cref="IsTap"/>.</param>
    /// <param name="zone">The climber's zone.</param>
    /// <returns>The instant; <see cref="Of"/> gives a picked climb the day that was picked.</returns>
    public static DateTimeOffset InstantOf(DateTimeOffset stored, bool? timeIsWallClock, TimeZoneInfo zone) =>
        IsTap(stored, timeIsWallClock) ? stored : At(stored.UtcDateTime, zone);

    /// <summary>The stored zone of <paramref name="userId"/>. Not the device's: two devices have to agree on the day.</summary>
    /// <param name="db">Any context.</param>
    /// <param name="userId">The person.</param>
    /// <returns>Their zone, or UTC while it is not known.</returns>
    public static async Task<TimeZoneInfo> ZoneOfAsync(BlocwerkDbContext db, Guid userId) =>
        Zone(await db.Users.Where(u => u.Id == userId).Select(u => u.TimeZoneId).FirstOrDefaultAsync());
}
