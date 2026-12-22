// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Helpers;

public static class GradeScale
{
    public static readonly (string V, string Font)[] Grades =
    [
        ("VB", "3"),
        ("V0-", "3+"),
        ("V0", "4"),
        ("V0+", "4+"),
        ("V1", "5"),
        ("V2", "5+"),
        ("V2", "6A"),
        ("V3", "6A+"),
        ("V4-", "6B"),
        ("V4+", "6B+"),
        ("V5", "6C"),
        ("V5+", "6C+"),
        ("V6", "7A"),
        ("V7", "7A+"),
        ("V8", "7B"),
        ("V8+", "7B+"),
        ("V9", "7C"),
        ("V10", "7C+"),
        ("V11", "8A"),
        ("V12", "8A+"),
        ("V13", "8B"),
        ("V14", "8B+"),
        ("V15", "8C"),
    ];

    public static string[] VGrades => Grades.Select(g => g.V).Distinct().ToArray();

    public static string[] FontGrades => Grades.Select(g => g.Font).Distinct().ToArray();

    /// <summary>What a picker offers: the whole grades of a scale, on a wall that allows them with the in-between ones.</summary>
    /// <param name="font">True for the Font scale, false for the V scale.</param>
    /// <param name="inBetween">Whether the wall allows in-between grades.</param>
    /// <returns>The grades, easiest first.</returns>
    public static IReadOnlyList<string> Offered(bool font, bool inBetween) =>
        inBetween ? (font ? InBetweenGrades.FontLadder : InBetweenGrades.VLadder) : (font ? FontGrades : VGrades);

    public static string? ToFont(string vGrade)
    {
        return Grades.FirstOrDefault(g => g.V == vGrade).Font ?? InBetweenGrades.ToFont(vGrade);
    }

    /// <summary>The hardest Font grade a label stands for, for the upper end of a range: "V2" is 5+ and 6A, so 6A.</summary>
    /// <param name="grade">The grade, in either scale.</param>
    /// <returns>The Font grade; a grade that is in no scale comes back unchanged.</returns>
    public static string HardestFont(string grade) => Grades.LastOrDefault(g => g.V == grade).Font ?? ToFont(grade) ?? grade;

    public static string? ToV(string fontGrade)
    {
        return Grades.FirstOrDefault(g => g.Font == fontGrade).V ?? InBetweenGrades.ToV(fontGrade);
    }

    /// <summary>The scale's own spelling of a grade typed in any case ("6a+" is "6A+"), or null when neither scale has it.</summary>
    public static string? Spelling(string? grade)
    {
        var typed = grade?.Trim();
        return InBetweenGrades.FontLadder.Concat(InBetweenGrades.VLadder).FirstOrDefault(g => string.Equals(g, typed, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Which scale a stored grade is written in: true for Fontainebleau, false for the V-Scale, null when it is
    /// empty or in neither (the two scales share no grade string). An in-between grade (<see cref="InBetweenGrades"/>)
    /// belongs to its neighbours' scale.
    /// </summary>
    public static bool? IsFont(string? grade)
    {
        if (string.IsNullOrWhiteSpace(grade))
        {
            return null;
        }

        if (InBetweenGrades.Is(grade))
        {
            return !grade.StartsWith('V');
        }

        if (FontGrades.Contains(grade))
        {
            return true;
        }

        return VGrades.Contains(grade) ? false : null;
    }

    /// <summary>
    /// Whether a grade is a whole grade of either scale: what may be stored where in-between grades are not allowed.
    /// <see cref="IsFont"/> only says how to read a grade, and knows the in-between ones too.
    /// </summary>
    /// <param name="grade">The grade.</param>
    /// <returns>True for a grade of <see cref="Grades"/>.</returns>
    public static bool IsWhole(string? grade) => IsFont(grade) is not null && !InBetweenGrades.Is(grade);

    /// <summary>
    /// The next easier grade that reads differently to the viewer: on 6A a Font reader steps to 5+, a V reader to 5, because
    /// 5+ and 6A are both V2.
    /// </summary>
    /// <param name="grade">The grade, in either scale.</param>
    /// <param name="useFont">Whether the viewer reads the Font scale.</param>
    /// <param name="inBetween">Whether the wall allows in-between grades, which makes the step a half one.</param>
    /// <returns>The Font grade below, or null at the end of the scale (3) and for an unknown grade.</returns>
    public static string? Below(string? grade, bool useFont, bool inBetween) => Step(grade, useFont, inBetween, -1);

    /// <summary>The next harder grade that reads differently to the viewer, as <see cref="Below"/>.</summary>
    /// <param name="grade">The grade, in either scale.</param>
    /// <param name="useFont">Whether the viewer reads the Font scale.</param>
    /// <param name="inBetween">Whether the wall allows in-between grades, which makes the step a half one.</param>
    /// <returns>The Font grade above, or null at the end of the scale (8C) and for an unknown grade.</returns>
    public static string? Above(string? grade, bool useFont, bool inBetween) => Step(grade, useFont, inBetween, 1);

    /// <summary>
    /// The grade a picked label means. "V2" is both 5+ and 6A, so a label that reads the same as <paramref name="near"/> is
    /// that grade.
    /// </summary>
    /// <param name="label">The label, in either scale.</param>
    /// <param name="near">The grade the pick started from, usually the boulder's.</param>
    /// <returns><paramref name="near"/>, else the Font grade, or null for an unknown label.</returns>
    public static string? FromLabel(string? label, string? near)
    {
        if (IsFont(label) is not { } font)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(near) && Display(near, font) == label)
        {
            return near;
        }

        return font ? label : ToFont(label!);
    }

    /// <summary>
    /// A grade sent for something that has one already: the stored grade as it is when the sent label reads as it, so that a
    /// form which only changed the scale changes nothing. Any other text comes back as sent.
    /// </summary>
    /// <param name="sent">The grade as sent; null and empty pass.</param>
    /// <param name="stored">The grade stored now.</param>
    /// <returns>What to store.</returns>
    public static string? KeepStored(string? sent, string? stored) =>
        !string.IsNullOrEmpty(stored) && Spelling(sent) is { } label && FromLabel(label, stored) == stored ? stored : sent;

    private static string? Step(string? grade, bool useFont, bool inBetween, int by)
    {
        if (IsFont(grade) is not { } font)
        {
            return null;
        }

        // A half step kept on a wall that no longer allows them still has its whole neighbours around it.
        var from = font ? grade! : ToFont(grade!)!;
        var ladder = InBetweenGrades.FontLadder.Where(g => inBetween || g == from || !InBetweenGrades.Is(g)).ToList();
        for (var i = ladder.IndexOf(from) + by; i >= 0 && i < ladder.Count; i += by)
        {
            if (Display(ladder[i], useFont) != Display(from, useFont))
            {
                return ladder[i];
            }
        }

        return null;
    }

    public static string Display(string grade, bool useFont)
    {
        if (useFont)
        {
            var font = ToFont(grade);
            return font ?? grade;
        }

        var v = ToV(grade);
        return v ?? grade;
    }
}
