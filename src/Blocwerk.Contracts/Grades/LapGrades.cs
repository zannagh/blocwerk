// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Helpers;

/// <summary>
/// The grades of a circuit: a boulder climbed in laps, with a grade per number of laps. The boulder's own grade is the
/// grade of one lap; its lap grades are those of two, three and more laps, in that order. A boulder without lap grades
/// is no circuit.
/// </summary>
public static class LapGrades
{
    /// <summary>The most laps a setter can grade, the first one included.</summary>
    public const int MaxGradedLaps = 20;

    /// <summary>The most laps one log entry can carry.</summary>
    public const int MaxLoggedLaps = 99;

    /// <summary>
    /// The grade that <paramref name="laps"/> finished laps count at. Laps nobody stated count as one, which is also what
    /// an entry says that was logged before the boulder became a circuit. More laps than the setter graded count at the
    /// last graded number.
    /// </summary>
    /// <param name="grade">The boulder's grade: one lap.</param>
    /// <param name="lapGrades">The grades of two and more laps; null or empty for a boulder that is no circuit.</param>
    /// <param name="laps">The finished laps, or null when not stated.</param>
    /// <returns>The grade, or null for a boulder without one.</returns>
    public static string? GradeFor(string? grade, IReadOnlyList<string>? lapGrades, int? laps) =>
        lapGrades is { Count: > 0 } && laps is > 1
            ? lapGrades[Math.Min(laps.Value - 2, lapGrades.Count - 1)]
            : grade;

    /// <summary>What a short label shows of a boulder's grade: a circuit's range ("5–6B"), else the grade itself.</summary>
    /// <param name="grade">The boulder's grade: one lap.</param>
    /// <param name="lapGrades">The grades of two and more laps; null or empty for a boulder that is no circuit.</param>
    /// <returns>The label, or null without a grade.</returns>
    public static string? Label(string? grade, IReadOnlyList<string>? lapGrades) =>
        lapGrades is { Count: > 0 } ? BoulderFamilies.GradeRange([grade, .. lapGrades]) : grade;

    /// <summary>"1 lap", "2 laps".</summary>
    /// <param name="laps">The number of laps.</param>
    /// <returns>The words.</returns>
    public static string Count(int laps) => laps == 1 ? "1 lap" : $"{laps} laps";
}
