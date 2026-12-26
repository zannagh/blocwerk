// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// What a gym's map is narrowed to: any of some hold colours, an easiest and a hardest grade as shown, and one style or hold type.
/// </summary>
public sealed record GymMapFilter(IReadOnlyList<string> Colors, string? From = null, string? To = null, SectionTag? Like = null)
{
    /// <summary>Nothing left out.</summary>
    public static readonly GymMapFilter None = new([]);

    /// <summary>Gets a value indicating whether anything is left out.</summary>
    public bool IsSet => Colors.Count > 0 || From is not null || To is not null || Like is not null;

    /// <summary>From the address: only the colours, grades, styles and hold types that are offered here count.</summary>
    public static GymMapFilter Read(
        string? colors, string? from, string? to, IReadOnlyList<string> offered, ShownGrades grades, string? like = null, IReadOnlyList<SectionTag>? tags = null)
    {
        var asked = colors?.Split(',') ?? [];
        var read = new GymMapFilter([.. offered.Where(asked.Contains)], grades.All.FirstOrDefault(g => g == from), Like: SectionTag.FromSlug(like, tags ?? []));
        return read.Hardest(grades.All.FirstOrDefault(g => g == to), grades);
    }

    /// <summary>Picks a colour, or takes it back.</summary>
    public GymMapFilter Toggle(string color) => this with { Colors = Colors.Contains(color) ? [.. Colors.Where(c => c != color)] : [.. Colors, color] };

    /// <summary>Sets the easiest grade, empty for any; a hardest one below it comes along.</summary>
    public GymMapFilter Easiest(string? grade, ShownGrades grades)
    {
        var from = string.IsNullOrEmpty(grade) ? null : grade;
        return this with { From = from, To = Past(from, To, grades) ? from : To };
    }

    /// <summary>Sets the hardest grade, empty for any; an easiest one above it comes along.</summary>
    public GymMapFilter Hardest(string? grade, ShownGrades grades)
    {
        var to = string.IsNullOrEmpty(grade) ? null : grade;
        return this with { To = to, From = Past(From, to, grades) ? to : From };
    }

    /// <summary>Whether a boulder of this colour, stored grade and these styles and hold types stays.</summary>
    public bool Matches(string? color, string? grade, SectionBoulderTags? tags, ShownGrades grades) =>
        (Colors.Count == 0 || (color is not null && Colors.Contains(color))) && grades.Within(grade, From, To) && Like?.Has(tags) != false;

    /// <summary>The filter in words: "Red, Blue · 6A and up · Dynamic".</summary>
    public string Words()
    {
        var range = (From, To) switch
        {
            (null, null) => null,
            (null, _) => $"up to {To}",
            (_, null) => $"{From} and up",
            _ => From == To ? From : $"{From} to {To}",
        };
        return string.Join(" · ", new[] { string.Join(", ", Colors.Select(SectionColors.Name)), range, Like?.Label }.Where(t => !string.IsNullOrEmpty(t)));
    }

    private static bool Past(string? from, string? to, ShownGrades grades) =>
        from is not null && to is not null && grades.All.ToList().IndexOf(from) > grades.All.ToList().IndexOf(to);
}
