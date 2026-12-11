// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The times of one demo copy: every copied time (a tick, a rating, a set or publish date, a link) is cut to its day
/// (midnight UTC) and moved back by the same random number of days, drawn once per copy. Nobody can read from the demo
/// at what time, or on which day, a person climbed, while the order of days and the gaps between them stay as they were.
/// </summary>
internal sealed class DemoDates
{
    /// <summary>The fewest days a copy moves its times back.</summary>
    public const int MinShiftDays = 1;

    /// <summary>The most days a copy moves its times back.</summary>
    public const int MaxShiftDays = 7;

    /// <summary>Initializes a new instance of the <see cref="DemoDates"/> class with a random shift.</summary>
    public DemoDates()
        : this(RandomNumberGenerator.GetInt32(MinShiftDays, MaxShiftDays + 1))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DemoDates"/> class.</summary>
    /// <param name="shiftDays">How many days every time moves back.</param>
    public DemoDates(int shiftDays)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(shiftDays, MinShiftDays);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(shiftDays, MaxShiftDays);
        ShiftDays = shiftDays;
    }

    /// <summary>How many days this copy moves its times back.</summary>
    public int ShiftDays { get; }

    /// <summary>The demo's time for <paramref name="time"/>: its UTC day, moved back by <see cref="ShiftDays"/>.</summary>
    /// <param name="time">A time of the source wall.</param>
    /// <returns>Midnight UTC of the shifted day.</returns>
    public DateTimeOffset Blur(DateTimeOffset time) =>
        new DateTimeOffset(time.UtcDateTime.Date, TimeSpan.Zero).AddDays(-ShiftDays);

    /// <summary>As <see cref="Blur(DateTimeOffset)"/>, null staying null.</summary>
    /// <param name="time">A time of the source wall, or none.</param>
    /// <returns>The shifted day, or null.</returns>
    public DateTimeOffset? Blur(DateTimeOffset? time) => time is { } t ? Blur(t) : null;
}
