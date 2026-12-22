// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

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

    /// <summary>The first instant of <paramref name="day"/>.</summary>
    /// <param name="day">The day.</param>
    /// <param name="zone">The person's zone.</param>
    /// <returns>Midnight there, at offset zero. Where the clocks skip midnight, the moment they change; where it comes twice, the first.</returns>
    public static DateTimeOffset Start(DateOnly day, TimeZoneInfo zone)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        if (zone.IsInvalidTime(midnight))
        {
            // The offset from before the change turns the skipped midnight into the very moment of the change.
            return new DateTimeOffset(midnight, zone.GetUtcOffset(midnight.AddHours(-3))).ToUniversalTime();
        }

        var offset = zone.IsAmbiguousTime(midnight) ? zone.GetAmbiguousTimeOffsets(midnight).Max() : zone.GetUtcOffset(midnight);
        return new DateTimeOffset(midnight, offset).ToUniversalTime();
    }

    /// <summary>The first instant after <paramref name="day"/>.</summary>
    /// <param name="day">The day.</param>
    /// <param name="zone">The person's zone.</param>
    /// <returns>The start of the next day.</returns>
    public static DateTimeOffset End(DateOnly day, TimeZoneInfo zone) => Start(day.AddDays(1), zone);
}
