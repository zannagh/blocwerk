// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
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
    private readonly bool font;
    private readonly List<string> all;

    // By a level's id: what of all it is picked as.
    private readonly Dictionary<Guid, string> picks = [];
    private readonly Dictionary<string, string> names = [];

    internal ShownGrades(IEnumerable<(string? Grade, BoulderLevel? Level)> hanging, GradeReader reader)
    {
        var boulders = hanging.ToList();
        font = reader.Font;
        ByLevel = reader.SeesLevels && boulders.Any(b => b.Level is not null);
        all = ByLevel
            ? ByName(boulders.Select(b => b.Level).OfType<BoulderLevel>())
            : [.. boulders.SelectMany(b => Offered(b.Grade, b.Level)).Where(g => Place(g) >= 0).OrderBy(Place).Select(g => GradeScale.Display(g!, font)).Distinct()];
    }

    /// <summary>
    /// Gets what a picker offers, as the filter, the address and the remembered filter have it: a grade as it is shown, a level
    /// by its id, so that a new name changes nothing. <see cref="Name"/> says it.
    /// </summary>
    public IReadOnlyList<string> All => all;

    /// <summary>Gets a value indicating whether these are the gym's levels.</summary>
    public bool ByLevel { get; }

    /// <summary>Gets which names these are: a range picked among others means nothing here.</summary>
    public string Scale => ByLevel ? "levels" : font ? "font" : "v";

    /// <summary>One of <see cref="All"/> as the reader is shown it.</summary>
    public string Name(string pick) => names.GetValueOrDefault(pick, pick);

    /// <summary>The one of <see cref="All"/> that was kept, or null when it is not there.</summary>
    public string? Find(string? kept) =>
        !GymFilterMemory.IsLevel(kept) ? all.Find(g => g == kept)
        : Guid.TryParse(kept![GymFilterMemory.LevelMark.Length..], out var id) ? picks.GetValueOrDefault(id)
        : null;

    /// <summary>Whether a boulder's stored grade, or its level, lies between two of <see cref="All"/>; an empty end is open.</summary>
    public bool Within(string? grade, BoulderLevel? level, string? from, string? to)
    {
        var (low, high) = (string.IsNullOrEmpty(from) ? -1 : all.IndexOf(from), string.IsNullOrEmpty(to) ? int.MaxValue : all.IndexOf(to));
        return (low < 0 && high == int.MaxValue) || Places(grade, level).Any(at => at >= 0 && at >= low && at <= high);
    }

    // An open top is offered as its lowest grade only, though every harder one that hangs finds it too.
    private static IEnumerable<string?> Offered(string? grade, BoulderLevel? level) =>
        level is { To: null } && IsRough(grade, level) ? [level.From] : Ends(grade, level);

    // The grade itself, the two around one in between, or the whole range of a boulder with only a level.
    private static IEnumerable<string?> Ends(string? grade, BoulderLevel? level) =>
        level is not null && IsRough(grade, level) ? GradeScale.FontGrades.Where(g => Holds(level, g)) : Own(grade);

    // Whether a boulder stands for its level's whole range. One that is archived keeps its grade when the level's range moves
    // on: outside of it, it is found by the grade it is shown with.
    private static bool IsRough(string? grade, BoulderLevel level) =>
        !level.IsExact && (Own(grade).All(g => Place(g) < 0) || Own(grade).Any(g => Holds(level, g)));

    private static IEnumerable<string?> Own(string? grade) =>
        InBetweenGrades.Neighbours(grade) is { } between ? [between.Lower, between.Upper] : [grade];

    private static bool Holds(BoulderLevel level, string? grade) => Place(grade) >= Place(level.From) && Place(grade) <= Top(level);

    private static int Top(BoulderLevel level) => level.To is null ? int.MaxValue : Place(level.To);

    // Levels that read the same are one pick, as nobody could tell them apart: the level offered now stands for a retired one.
    private List<string> ByName(IEnumerable<BoulderLevel> levels)
    {
        var groups = levels.DistinctBy(l => l.Id)
            .GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .Select(same => same.OrderBy(l => l.IsRetired).ThenBy(l => Place(l.From)).ThenBy(Top).ThenBy(l => l.Id).ToList())
            .OrderBy(same => Place(same[0].From)).ThenBy(same => Top(same[0])).ThenBy(same => same[0].IsRetired);
        var offered = new List<string>();
        foreach (var same in groups)
        {
            var pick = GymFilterMemory.LevelMark + same[0].Id;
            offered.Add(pick);
            names[pick] = same[0].Name;
            foreach (var level in same)
            {
                picks[level.Id] = pick;
            }
        }

        return offered;
    }

    // Where a boulder stands among all; -1 for what is not there.
    private IEnumerable<int> Places(string? grade, BoulderLevel? level) =>
        ByLevel
            ? [level is not null && picks.TryGetValue(level.Id, out var pick) ? all.IndexOf(pick) : -1]
            : Ends(grade, level).Select(At);

    private int At(string? grade) => Place(grade) >= 0 ? all.IndexOf(GradeScale.Display(grade!, font)) : -1;

    // The place on the Font scale, whatever the grade is stored as; -1 without one that is known.
    private static int Place(string? grade) =>
        grade is null ? -1 : Array.IndexOf(GradeScale.FontGrades, GradeScale.IsFont(grade) == true ? grade : GradeScale.ToFont(grade));
}
