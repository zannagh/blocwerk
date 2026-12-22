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

    /// <summary>How many numbers of laps have a grade: 1 for a boulder that is no circuit.</summary>
    /// <param name="lapGrades">The grades of two and more laps, or null.</param>
    public static int GradedLaps(IReadOnlyList<string>? lapGrades) => 1 + (lapGrades?.Count ?? 0);

    /// <summary>The graded number of laps that <paramref name="laps"/> finished laps count as, as <see cref="GradeFor"/> does.</summary>
    /// <param name="lapGrades">The grades of two and more laps, or null.</param>
    /// <param name="laps">The finished laps, or null when not stated.</param>
    public static int LapFor(IReadOnlyList<string>? lapGrades, int? laps) => Math.Clamp(laps ?? 1, 1, GradedLaps(lapGrades));
}
