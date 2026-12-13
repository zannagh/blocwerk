// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The times of a demo copy: every copied time (a tick, a rating, a set or publish date, a link) is cut to its day
/// (midnight UTC) and moved back by a number of days drawn once per source wall and stored on it
/// (<see cref="Entities.Wall.DemoDayShift"/>). Every copy and every refresh of the same wall uses that one shift, so
/// comparing several copies tells nothing: a fresh shift per copy would let anybody who saw two copies line them up and
/// read the real day. Nobody can read from the demo at what time, or on which day, a person climbed.
/// </summary>
/// <remarks>
/// Accepted limit: the order of days and the gaps between them are kept, so the stats still read as a real wall's. Who
/// knows two of a person's climbing days could line them up with the demo's on a tiny wall, where few pseudonyms climb;
/// the shift hides the days themselves, not their rhythm.
/// </remarks>
internal sealed class DemoDates
{
    /// <summary>The fewest days a copy moves its times back.</summary>
    public const int MinShiftDays = 1;

    /// <summary>The most days a copy moves its times back.</summary>
    public const int MaxShiftDays = 7;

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

    /// <summary>
    /// The times of a copy of <paramref name="sourceId"/>: its stored shift, drawn and stored now when it has none. The
    /// draw is written only where none is stored yet, and read back, so two first copies at once agree on one shift.
    /// </summary>
    /// <param name="db">The copy's context.</param>
    /// <param name="sourceId">The wall copied from.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The copy's times.</returns>
    public static async Task<DemoDates> ForSourceAsync(BlocwerkDbContext db, Guid sourceId, CancellationToken ct)
    {
        var drawn = RandomNumberGenerator.GetInt32(MinShiftDays, MaxShiftDays + 1);

        // An update the feed does not see: the source wall's readers have nothing to reload.
        await db.Walls.IgnoreQueryFilters()
            .Where(w => w.Id == sourceId && w.DemoDayShift == null)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.DemoDayShift, drawn), ct);
        var stored = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.Id == sourceId)
            .Select(w => w.DemoDayShift)
            .SingleAsync(ct);
        return new DemoDates(stored is { } shift and >= MinShiftDays and <= MaxShiftDays ? shift : drawn);
    }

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
