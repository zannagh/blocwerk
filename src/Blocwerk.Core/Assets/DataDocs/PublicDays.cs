// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Assets.DataDocs;

/// <summary>
/// The moments a visitor of a public wall reads: the day something was made, never the time, which would tell when
/// somebody was at the wall. A day is written as its noon in UTC, so it reads as the same day in most of the world. What was
/// made on one day stays in its order, a second apart, because the app sorts by this value.
/// </summary>
internal static class PublicDays
{
    /// <summary>The day of a moment.</summary>
    /// <param name="at">The moment.</param>
    /// <returns>Noon of its day in UTC.</returns>
    public static DateTimeOffset Of(DateTimeOffset at) => new(at.UtcDateTime.Date.AddHours(12), TimeSpan.Zero);

    /// <summary>The days of many things, in their order within each day.</summary>
    /// <param name="made">Each thing and when it was made.</param>
    /// <returns>Per thing, the moment to show.</returns>
    public static IReadOnlyDictionary<Guid, DateTimeOffset> Of(IEnumerable<(Guid Id, DateTimeOffset At)> made) =>
        made.GroupBy(m => Of(m.At))
            .SelectMany(day => day.OrderBy(m => m.At).ThenBy(m => m.Id).Select((m, i) => (m.Id, At: day.Key.AddSeconds(i))))
            .ToDictionary(m => m.Id, m => m.At);
}
