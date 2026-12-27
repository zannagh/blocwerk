// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;

namespace Blocwerk.Core.Services.Sessions;

/// <summary>The answer to a changed past session: its new day and hours, and how many climbs were held at a shorter end.</summary>
internal static class PastSessionChangeMessage
{
    /// <summary>The sentences.</summary>
    /// <param name="from">The new start.</param>
    /// <param name="to">The new end.</param>
    /// <param name="held">Climbs held at the end.</param>
    /// <param name="zone">The climber's zone.</param>
    /// <param name="now">Now: another year is named.</param>
    /// <returns>One or two sentences.</returns>
    public static string For(DateTimeOffset from, DateTimeOffset to, int held, TimeZoneInfo zone, DateTimeOffset now)
    {
        var (start, end) = (TimeZoneInfo.ConvertTime(from, zone), TimeZoneInfo.ConvertTime(to, zone));
        var dayFormat = start.Year == TimeZoneInfo.ConvertTime(now, zone).Year ? "ddd d MMM" : "ddd d MMM yyyy";
        var moved = string.Create(
            CultureInfo.InvariantCulture, $"Moved to {start.ToString(dayFormat, CultureInfo.InvariantCulture)}, {start:HH:mm} – {end:HH:mm}.");
        return held switch
        {
            0 => moved,
            1 => $"{moved} 1 climb was after the new end and now sits at it.",
            _ => $"{moved} {held} climbs were after the new end and now sit at it.",
        };
    }
}
