// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The grades that hang somewhere, as the reader's scale shows them, the easiest first. A range is compared by what is
/// shown: "V5" to "V5" takes both Font grades that read as V5. A grade in between ("6A/6A+") is offered and found as both its
/// neighbours.
/// </summary>
public sealed class ShownGrades(IEnumerable<string?> hanging, bool font)
{
    private readonly List<string> all = [.. hanging.SelectMany(Ends).Where(g => Place(g) >= 0).OrderBy(Place).Select(g => GradeScale.Display(g!, font)).Distinct()];

    /// <summary>Gets what a picker offers.</summary>
    public IReadOnlyList<string> All => all;

    /// <summary>Whether a stored grade lies between two of <see cref="All"/>; an empty end is open.</summary>
    public bool Within(string? grade, string? from, string? to)
    {
        var (low, high) = (string.IsNullOrEmpty(from) ? -1 : all.IndexOf(from), string.IsNullOrEmpty(to) ? int.MaxValue : all.IndexOf(to));
        return (low < 0 && high == int.MaxValue) || Ends(grade).Any(end => At(end) is var at && at >= 0 && at >= low && at <= high);
    }

    // The grade itself, or the two around one in between.
    private static IEnumerable<string?> Ends(string? grade) =>
        InBetweenGrades.Neighbours(grade) is { } between ? [between.Lower, between.Upper] : [grade];

    private int At(string? grade) => Place(grade) >= 0 ? all.IndexOf(GradeScale.Display(grade!, font)) : -1;

    // The place on the Font scale, whatever the grade is stored as; -1 without one that is known.
    private static int Place(string? grade) =>
        grade is null ? -1 : Array.IndexOf(GradeScale.FontGrades, GradeScale.IsFont(grade) == true ? grade : GradeScale.ToFont(grade));
}
