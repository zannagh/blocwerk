// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>A change somebody makes to a gym's table of levels, so that what is proposed is a table the gym can save.</summary>
internal static class GradeLevelDraft
{
    /// <summary>The offered levels as rows.</summary>
    public static IReadOnlyList<GradeLevelRow> Rows(GymGradeTable table) =>
        table.Levels.Where(l => !l.IsRetired).Select(l => new GradeLevelRow(l.Id, l.Name, l.From, l.To, l.CountsAs)).ToList();

    /// <summary>Whether a harder level fits above the top one.</summary>
    public static bool CanAdd(IReadOnlyList<GradeLevelRow> rows) =>
        rows.Count is > 0 and < GradeLevelRules.MaxLevels && Above(rows[^1]) < GradeScale.FontGrades.Length;

    /// <summary>
    /// The table with one more level on top, a grade above the last one. An open top closes at what it counted as, and the new
    /// one is open instead.
    /// </summary>
    public static IReadOnlyList<GradeLevelRow> Add(IReadOnlyList<GradeLevelRow> rows)
    {
        var top = rows[^1];
        var at = Above(top);
        var grade = GradeScale.FontGrades[at];
        var to = top.To is null ? null : GradeScale.FontGrades[Math.Max(at, Place(top.To))];
        var number = Enumerable.Range(rows.Count + 1, rows.Count + 1).First(n => rows.All(r => r.Name != n.ToString()));
        return [.. rows.SkipLast(1), top with { To = top.To ?? top.From }, new GradeLevelRow(null, number.ToString(), grade, to, grade)];
    }

    /// <summary>The table without one level.</summary>
    public static IReadOnlyList<GradeLevelRow> Remove(IReadOnlyList<GradeLevelRow> rows, int at) => rows.Where((_, i) => i != at).ToList();

    /// <summary>The table with one row changed. Its end does not lie below its start, and what it counts as stays in its range.</summary>
    public static IReadOnlyList<GradeLevelRow> Change(IReadOnlyList<GradeLevelRow> rows, int at, GradeLevelRow changed)
    {
        var low = Place(changed.From);
        var to = changed.To is null ? null : GradeScale.FontGrades[Math.Max(low, Place(changed.To))];
        var countsAs = to is null ? changed.From : GradeScale.FontGrades[Math.Clamp(Place(changed.CountsAs), low, Place(to))];
        return rows.Select((r, i) => i == at ? changed with { To = to, CountsAs = countsAs } : r).ToList();
    }

    // The place a level above this one starts at.
    private static int Above(GradeLevelRow top) => Math.Max(Place(top.From), Place(top.CountsAs)) + 1;

    private static int Place(string font) => Array.IndexOf(GradeScale.FontGrades, font);
}
