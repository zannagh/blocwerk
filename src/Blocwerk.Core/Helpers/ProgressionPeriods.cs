// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Helpers;

/// <summary>The days, weeks or months the charts under Activity are cut into.</summary>
internal static class ProgressionPeriods
{
    /// <summary>The periods from <paramref name="start"/> to <paramref name="end"/>; the first and last can reach beyond.</summary>
    /// <param name="groupBy">Days, ISO weeks or months.</param>
    /// <param name="start">The first day shown.</param>
    /// <param name="end">The last day shown.</param>
    /// <returns>Each period with the label under the chart.</returns>
    public static IEnumerable<(DateOnly Start, DateOnly End, string Label)> Enumerate(
        ProgressionGroupBy groupBy, DateOnly start, DateOnly end)
    {
        switch (groupBy)
        {
            case ProgressionGroupBy.Day:
                for (var d = start; d <= end; d = d.AddDays(1))
                {
                    yield return (d, d, d.ToString("dd.MM"));
                }

                break;

            case ProgressionGroupBy.Month:
                var month = new DateOnly(start.Year, start.Month, 1);
                var lastMonth = new DateOnly(end.Year, end.Month, 1);
                while (month <= lastMonth)
                {
                    yield return (month, month.AddMonths(1).AddDays(-1), month.ToString("MMM yy"));
                    month = month.AddMonths(1);
                }

                break;

            default: // Week: ISO weeks anchored on Monday.
                var weekStart = start.AddDays(-((7 + (int)start.DayOfWeek - (int)DayOfWeek.Monday) % 7));
                for (var w = weekStart; w <= end; w = w.AddDays(7))
                {
                    yield return (w, w.AddDays(6), w.ToString("dd.MM"));
                }

                break;
        }
    }
}
