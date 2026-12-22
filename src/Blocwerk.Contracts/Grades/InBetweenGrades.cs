// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Helpers;

/// <summary>
/// The grades between two neighbours of the scale, for walls that allow them: "6B+/6C", or "V4+/5" on the V scale. Made
/// from <see cref="GradeScale.Grades"/>, so there is no second list. Each scores the mean of its neighbours
/// (<see cref="GradeScoring.GetScore"/>) and a filter for either neighbour finds it.
/// </summary>
public static class InBetweenGrades
{
    // V is null where both neighbours share a V grade (5+ and 6A are both V2): the V scale has nothing in between there.
    private static readonly (string? V, string Font, int Lower)[] Steps = Enumerable.Range(0, GradeScale.Grades.Length - 1)
        .Select(i => (Lower: GradeScale.Grades[i], Upper: GradeScale.Grades[i + 1], Index: i))
        .Select(s => (
            s.Lower.V == s.Upper.V ? null : $"{s.Lower.V}/{s.Upper.V[1..]}",
            $"{s.Lower.Font}/{s.Upper.Font}",
            s.Index))
        .ToArray();

    /// <summary>Whether a stored grade is one of these, in either scale.</summary>
    /// <param name="grade">The grade.</param>
    /// <returns>True for an in-between grade.</returns>
    public static bool Is(string? grade) => Neighbours(grade) is not null;

    /// <summary>
    /// The two Font grades around an in-between grade of either scale. Never V grades: "V2/3" lies between 6A and 6A+, and
    /// V2 read back would be 5+.
    /// </summary>
    /// <param name="grade">The grade.</param>
    /// <returns>The neighbours, or null when it is not an in-between grade.</returns>
    public static (string Lower, string Upper)? Neighbours(string? grade)
    {
        if (string.IsNullOrEmpty(grade))
        {
            return null;
        }

        foreach (var step in Steps)
        {
            if (step.Font == grade || step.V == grade)
            {
                return (GradeScale.Grades[step.Lower].Font, GradeScale.Grades[step.Lower + 1].Font);
            }
        }

        return null;
    }

    /// <summary>The easier neighbour of an in-between grade, in the grade's own scale; any other grade unchanged.</summary>
    /// <param name="grade">The grade.</param>
    /// <returns>A whole grade, or what was given.</returns>
    public static string? Lowered(string? grade) =>
        Neighbours(grade) is { } between ? GradeScale.Display(between.Lower, GradeScale.IsFont(grade) == true) : grade;

    /// <summary>The Font name of a V in-between grade, or null.</summary>
    /// <param name="vGrade">The V grade.</param>
    /// <returns>The Font grade.</returns>
    public static string? ToFont(string vGrade) => Steps.FirstOrDefault(s => s.V == vGrade).Font;

    /// <summary>The V name of a Font in-between grade, or null; "5+/6A" is "V2", which both its neighbours are.</summary>
    /// <param name="fontGrade">The Font grade.</param>
    /// <returns>The V grade.</returns>
    public static string? ToV(string fontGrade)
    {
        var step = Steps.FirstOrDefault(s => s.Font == fontGrade);
        return step.Font is null ? null : step.V ?? GradeScale.Grades[step.Lower].V;
    }

    /// <summary>The V scale with its in-between grades, easiest first.</summary>
    public static IReadOnlyList<string> VLadder { get; } =
        GradeScale.Grades.SelectMany((g, i) => i < Steps.Length ? new[] { g.V, Steps[i].V } : [g.V]).OfType<string>().Distinct().ToList();

    /// <summary>The Font scale with its in-between grades, easiest first.</summary>
    public static IReadOnlyList<string> FontLadder { get; } =
        GradeScale.Grades.SelectMany((g, i) => i < Steps.Length ? new[] { g.Font, Steps[i].Font } : [g.Font]).ToList();
}
