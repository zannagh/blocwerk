// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>What a gym's table of levels may look like, and which level fits a grade.</summary>
public static class GradeLevelRules
{
    /// <summary>The most levels a gym can offer.</summary>
    public const int MaxLevels = 20;

    public const string CountMessage = "A gym has between 1 and 20 levels.";
    public const string NameMessage = "Each level needs a name of at most 8 characters, and no two the same.";
    public const string GradeMessage = "Each level needs a range of whole grades, the easier one first.";
    public const string CountsAsMessage = "What a level counts as has to lie in its range.";
    public const string OpenMessage = "Only the top level can be open to the top.";
    public const string RisingMessage = "The levels have to go up. Each one must start higher and count as more than the one before.";

    // The grades a gym starts from: from, to (null: open), counts as.
    private static readonly (string From, string? To, string CountsAs)[] Usual =
    [
        ("3", "4", "3+"), ("4", "5", "4+"), ("5", "6A", "5+"), ("5+", "6A+", "6A"),
        ("6A+", "6B+", "6B"), ("6B+", "6C+", "6C"), ("6C+", "7A+", "7A"), ("7B", null, "7B"),
    ];

    /// <summary>Eight levels, "1" to "8", as a start.</summary>
    public static IReadOnlyList<GradeLevelRow> Eight { get; } =
        Usual.Select((r, i) => new GradeLevelRow(null, (i + 1).ToString(), r.From, r.To, r.CountsAs)).ToList();

    /// <summary>The counts-as offered for a range: its middle, of two middles the easier; the lowest grade of an open one.</summary>
    public static string Suggested(string from, string? to)
    {
        var (low, high) = (Place(from), Place(to));
        return low >= 0 && high >= low ? GradeScale.FontGrades[(low + high) / 2] : from;
    }

    /// <summary>The table as it is stored, or the refusal of what is wrong with it.</summary>
    public static IReadOnlyList<GradeLevelRow> Checked(IReadOnlyList<GradeLevelRow> rows)
    {
        if (rows.Count is < 1 or > MaxLevels)
        {
            throw new UserFacingException(CountMessage);
        }

        var ids = rows.Select(r => r.Id).OfType<Guid>().ToList();
        if (ids.Distinct().Count() != ids.Count)
        {
            throw new UserFacingException(GymGradeLevelService.ChangedMessage);
        }

        var clean = rows.Select(r => r with { Name = r.Name?.Trim() ?? string.Empty, CountsAs = r.To is null ? r.From : r.CountsAs }).ToList();
        if (clean.Any(r => r.Name.Length is 0 or > GymGradeLevel.NameMaxLength)
            || clean.Select(r => r.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != clean.Count)
        {
            throw new UserFacingException(NameMessage);
        }

        clean.ForEach(r => ProhibitedWordList.EnsureAllowed(r.Name));
        if (clean.Any(r => Place(r.From) < 0 || Place(r.CountsAs) < 0 || (r.To is not null && Place(r.To) < Place(r.From))))
        {
            throw new UserFacingException(GradeMessage);
        }

        if (clean.Any(r => Place(r.CountsAs) < Place(r.From) || (r.To is not null && Place(r.CountsAs) > Place(r.To))))
        {
            throw new UserFacingException(CountsAsMessage);
        }

        if (clean.SkipLast(1).Any(r => r.To is null))
        {
            throw new UserFacingException(OpenMessage);
        }

        var pairs = clean.Zip(clean.Skip(1));
        return pairs.All(p => Place(p.Second.From) > Place(p.First.From) && Place(p.Second.CountsAs) > Place(p.First.CountsAs))
            ? clean
            : throw new UserFacingException(RisingMessage);
    }

    /// <summary>
    /// The offered level a grade belongs to: of those whose range holds it the one that counts as the nearest grade, else of
    /// all the one that counts as the nearest; on a tie the easier. A grade in between is measured from its middle. The level
    /// the boulder has stays while its range holds the grade.
    /// </summary>
    /// <param name="levels">The gym's levels.</param>
    /// <param name="grade">The grade.</param>
    /// <param name="current">The level the boulder has, or null.</param>
    /// <returns>The level, or null when none is offered or the grade is in no scale.</returns>
    public static GymGradeLevel? Fit(IEnumerable<GymGradeLevel> levels, string? grade, Guid? current = null)
    {
        var all = levels.ToList();
        if (Middle(grade) is not { } at)
        {
            return null;
        }

        if (all.FirstOrDefault(l => l.Id == current) is { } kept && Holds(kept, at))
        {
            return kept;
        }

        var offered = all.Where(l => !l.IsRetired).OrderBy(l => l.Position).ToList();
        var holding = offered.Where(l => Holds(l, at)).ToList();
        return (holding.Count > 0 ? holding : offered).OrderBy(l => Math.Abs(Place(l.CountsAs) - at)).ThenBy(l => l.Position).FirstOrDefault();
    }

    /// <summary>Where a grade lies beside a closed range: 1 above it, -1 below, 0 inside or when it is in no scale.</summary>
    public static int Side(string from, string to, string? grade) =>
        Middle(grade) is not { } at ? 0 : at > Place(to) ? 1 : at < Place(from) ? -1 : 0;

    private static bool Holds(GymGradeLevel level, double at) => at >= Place(level.From) && (level.To is null || at <= Place(level.To));

    // The place on the Font scale, half a step above its easier neighbour for a grade in between.
    private static double? Middle(string? grade)
    {
        if (InBetweenGrades.Neighbours(grade) is { } between)
        {
            return Place(between.Lower) + 0.5;
        }

        var font = GradeScale.IsFont(grade) == false ? GradeScale.ToFont(grade!) : grade;
        return Place(font) is >= 0 and var at ? at : null;
    }

    private static int Place(string? font) => font is null ? -1 : Array.IndexOf(GradeScale.FontGrades, font);
}
