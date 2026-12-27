// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;

namespace Blocwerk.Core.Services.Activities;

/// <summary>
/// The answer to a move. Its first sentence says only what Undo puts back; a removed empty entry is said in a second
/// sentence, with the fact that Undo does not bring it back.
/// </summary>
internal static class LogMoveMessage
{
    /// <summary>The sentences.</summary>
    /// <param name="day">The climb's new day.</param>
    /// <param name="place">Where it was.</param>
    /// <param name="removedDay">The day of the entry it left, when that one was removed.</param>
    /// <param name="today">Today, in the climber's zone: another year is named.</param>
    /// <returns>One or two sentences.</returns>
    public static string For(DateOnly day, LogPlace place, DateOnly? removedDay, DateOnly today)
    {
        var at = string.IsNullOrWhiteSpace(place.Name) ? string.Empty : $" at {place.Name}";
        var moved = $"Moved to {Day(day, today)}{at}.";
        return removedDay is { } removed
            ? $"{moved} The entry of {Day(removed, today)} was left empty and is removed; Undo does not bring it back."
            : moved;
    }

    private static string Day(DateOnly day, DateOnly today) =>
        day.ToString(day.Year == today.Year ? "ddd d MMM" : "ddd d MMM yyyy", CultureInfo.InvariantCulture);
}
