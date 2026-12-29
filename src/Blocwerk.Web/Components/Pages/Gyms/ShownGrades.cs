// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The grades that hang somewhere, as the reader is shown them, the easiest first: the gym's levels for whoever sees them,
/// else grades on their scale. A range is compared by what is shown: "V5" to "V5" takes both Font grades that read as V5. A
/// grade in between ("6A/6A+") is offered and found as both its neighbours, a boulder with only a level as every grade of
/// the level's range.
/// </summary>
public sealed class ShownGrades
{
    // A level can be called "5" as a Font grade is: this tells them apart in the address and the remembered filter.
    private const string LevelMark = "level:";

    private readonly bool font;
    private readonly List<string> all;

    internal ShownGrades(IEnumerable<(string? Grade, BoulderLevel? Level)> hanging, GradeReader reader)
    {
        var boulders = hanging.ToList();
        font = reader.Font;
        ByLevel = reader.SeesLevels && boulders.Any(b => b.Level is not null);
        all = ByLevel
            ? [.. boulders.Select(b => b.Level).OfType<BoulderLevel>().OrderBy(l => Place(l.From)).Select(l => l.Name).Distinct()]
            : [.. boulders.SelectMany(b => Offered(b.Grade, b.Level)).Where(g => Place(g) >= 0).OrderBy(Place).Select(g => GradeScale.Display(g!, font)).Distinct()];
    }

    /// <summary>Gets what a picker offers.</summary>
    public IReadOnlyList<string> All => all;

    /// <summary>Gets a value indicating whether these are the gym's levels.</summary>
    public bool ByLevel { get; }

    /// <summary>Gets which names these are: a range picked among others means nothing here.</summary>
    public string Scale => ByLevel ? "levels" : font ? "font" : "v";

    /// <summary>One of <see cref="All"/> as the address and the remembered filter have it.</summary>
    public string? Kept(string? shown) => ByLevel && shown is not null ? LevelMark + shown : shown;

    /// <summary>Whether a boulder's stored grade, or its level, lies between two of <see cref="All"/>; an empty end is open.</summary>
    public bool Within(string? grade, BoulderLevel? level, string? from, string? to)
    {
        var (low, high) = (string.IsNullOrEmpty(from) ? -1 : all.IndexOf(from), string.IsNullOrEmpty(to) ? int.MaxValue : all.IndexOf(to));
        return (low < 0 && high == int.MaxValue) || Places(grade, level).Any(at => at >= 0 && at >= low && at <= high);
    }

    // An open top is offered as its lowest grade only, though every harder one that hangs finds it too.
    private static IEnumerable<string?> Offered(string? grade, BoulderLevel? level) =>
        level is { IsExact: false, To: null } ? [level.From] : Ends(grade, level);

    // The grade itself, the two around one in between, or the whole range of a boulder with only a level.
    private static IEnumerable<string?> Ends(string? grade, BoulderLevel? level)
    {
        if (level is { IsExact: false })
        {
            return GradeScale.FontGrades.Where(g => Place(g) >= Place(level.From) && (level.To is null || Place(g) <= Place(level.To)));
        }

        return InBetweenGrades.Neighbours(grade) is { } between ? [between.Lower, between.Upper] : [grade];
    }

    // Where a boulder stands among all; -1 for what is not there.
    private IEnumerable<int> Places(string? grade, BoulderLevel? level) =>
        ByLevel ? [level is null ? -1 : all.IndexOf(level.Name)] : Ends(grade, level).Select(At);

    private int At(string? grade) => Place(grade) >= 0 ? all.IndexOf(GradeScale.Display(grade!, font)) : -1;

    // The place on the Font scale, whatever the grade is stored as; -1 without one that is known.
    private static int Place(string? grade) =>
        grade is null ? -1 : Array.IndexOf(GradeScale.FontGrades, GradeScale.IsFont(grade) == true ? grade : GradeScale.ToFont(grade));
}
