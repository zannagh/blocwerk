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

    /// <summary>Lap grades as they are stored: in the scale's own spelling ("6a" is "6A"), and none at all as null.</summary>
    /// <param name="lapGrades">The grades of two and more laps, as somebody sent them.</param>
    /// <returns>The grades to store.</returns>
    public static List<string>? Normalize(IReadOnlyList<string?>? lapGrades) =>
        lapGrades is { Count: > 0 } ? lapGrades.Select(g => GradeScale.Spelling(g) ?? g?.Trim() ?? string.Empty).ToList() : null;

    /// <summary>Why these lap grades cannot be stored, in words for the setter; null when they can.</summary>
    /// <param name="grade">The grade the boulder will have: one lap.</param>
    /// <param name="lapGrades">The grades of two and more laps; null or empty makes the boulder no circuit.</param>
    /// <returns>The reason, or null.</returns>
    public static string? Error(string? grade, IReadOnlyList<string?>? lapGrades)
    {
        if (lapGrades is not { Count: > 0 })
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(grade))
        {
            return "Set a grade for one lap first.";
        }

        if (lapGrades.Count >= MaxGradedLaps)
        {
            return $"A circuit can have grades for at most {MaxGradedLaps} laps.";
        }

        return lapGrades.Where(g => GradeScale.Spelling(g) is null).Select(g => $"Unknown grade '{g}'.").FirstOrDefault();
    }

    /// <summary>
    /// The lap grades in the other scale, for a form whose first grade changed scale. Going back gives the grades it came
    /// from: "V2" alone would come back as 5+, whatever it was.
    /// </summary>
    /// <param name="lapGrades">The grades now.</param>
    /// <param name="font">True for Fontainebleau, false for the V scale.</param>
    /// <param name="before">The grades as they were in the scale now asked for; null when there are none.</param>
    /// <returns>The grades; one the scale does not know stays as it is.</returns>
    public static List<string> InScale(IReadOnlyList<string> lapGrades, bool font, IReadOnlyList<string>? before = null)
    {
        return lapGrades.Select((grade, i) => before?.ElementAtOrDefault(i) is { } was && GradeScale.IsFont(was) == font && Converted(was, !font) == grade
            ? was
            : Converted(grade, font)).ToList();

        static string Converted(string grade, bool toFont) => (toFont ? GradeScale.ToFont(grade) : GradeScale.ToV(grade)) ?? grade;
    }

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
