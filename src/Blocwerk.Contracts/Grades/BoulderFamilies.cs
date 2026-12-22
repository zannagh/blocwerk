// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Helpers;

/// <summary>
/// How a boulder list folds families of variants, the same on the Server's list and in the offline client. A published
/// variant is hidden under its parent. A draft variant keeps its own row until it is published, or nobody could find it to
/// finish it, and never counts towards the family; an archived one stays in the archive, where it can be restored. A
/// historic boulder is no longer on the wall as set: it keeps its own row, as historic boulders do, and adds nothing to a family.
/// </summary>
public static class BoulderFamilies
{
    /// <summary>The rows of a list, by boulder. A boulder hidden under its parent has none.</summary>
    /// <param name="boulders">The boulders the viewer may see.</param>
    /// <returns>Each listed boulder's row.</returns>
    public static IReadOnlyDictionary<Guid, BoulderFamilyRow> Rows(IEnumerable<BoulderFamilyMember> boulders)
    {
        var members = boulders.ToList();
        var byId = members.ToDictionary(m => m.Id);
        var variants = members.Where(m => IsUnderParent(m, byId)).ToLookup(m => m.ParentId!.Value);
        return members
            .Where(m => !IsUnderParent(m, byId))
            .ToDictionary(m => m.Id, m => RowOf(m, variants[m.Id].ToList()));
    }

    /// <summary>The family's grade: "6A–7A" from lowest to highest by the grade scale, or one grade when all are equal.</summary>
    /// <param name="grades">The members' grades.</param>
    /// <returns>The range; null when no member has a grade.</returns>
    public static string? GradeRange(IEnumerable<string?> grades)
    {
        var all = grades.Where(g => !string.IsNullOrEmpty(g)).ToList();
        var scored = all.Where(g => GradeScoring.GetScore(g, false) > 0).OrderBy(g => GradeScoring.GetScore(g, false)).ToList();
        if (scored.Count == 0)
        {
            return all.FirstOrDefault();
        }

        var (lowest, highest) = (scored[0], scored[^1]);
        return GradeScoring.GetScore(lowest, false) == GradeScoring.GetScore(highest, false) ? lowest : $"{lowest}–{highest}";
    }

    /// <summary>Whether a row's family has a grade in the range. A family with no graded member stays, as an ungraded boulder does.</summary>
    /// <param name="row">The row.</param>
    /// <param name="minScore">The lowest score allowed, if any.</param>
    /// <param name="maxScore">The highest score allowed, if any.</param>
    /// <returns>True when the row belongs in the filtered list.</returns>
    public static bool MatchesGradeRange(BoulderFamilyRow row, int? minScore, int? maxScore)
    {
        var spans = row.Grades.Select(SpanOf).Where(s => s.Highest > 0).ToList();
        return spans.Count == 0 || spans.Any(s => (minScore is null || s.Highest >= minScore) && (maxScore is null || s.Lowest <= maxScore));
    }

    /// <summary>The lowest score of a grade filter, for <see cref="MatchesGradeRange"/>.</summary>
    /// <param name="easiest">The easiest grade picked, in either scale.</param>
    /// <returns>The score, or null for no bound.</returns>
    public static int? LowestOf(string? easiest) => Bound(easiest);

    /// <summary>The highest score of a grade filter: up to V2 reaches 6A, which is V2 as well as 5+ is.</summary>
    /// <param name="hardest">The hardest grade picked, in either scale.</param>
    /// <returns>The score, or null for no bound.</returns>
    public static int? HighestOf(string? hardest) => Bound(string.IsNullOrEmpty(hardest) ? null : GradeScale.HardestFont(hardest));

    /// <summary>
    /// Whether a list filter keeps a row: the row's own boulder or any variant it stands for passes <paramref name="test"/>,
    /// so a variant the viewer sent, favourited or set, or one that needs review, keeps its family in that filter.
    /// </summary>
    /// <typeparam name="T">The list's row type.</typeparam>
    /// <param name="head">The row's own boulder.</param>
    /// <param name="row">The row's family.</param>
    /// <param name="byId">Looks a variant up among the list's boulders; null when the list does not have it.</param>
    /// <param name="test">The filter.</param>
    /// <returns>True when a member passes.</returns>
    public static bool AnyMember<T>(T head, BoulderFamilyRow row, Func<Guid, T?> byId, Func<T, bool> test)
        where T : class =>
        test(head) || (row.VariantIds ?? []).Any(id => byId(id) is { } variant && test(variant));

    private static int? Bound(string? grade) => GradeScoring.GetScore(grade, false) is > 0 and var score ? score : null;

    // An in-between grade reaches from one neighbour to the other, so a filter for either finds it.
    private static (int Lowest, int Highest) SpanOf(string? grade)
    {
        var between = InBetweenGrades.Neighbours(grade);
        return (GradeScoring.GetScore(between?.Lower ?? grade, false), GradeScoring.GetScore(between?.Upper ?? grade, false));
    }

    private static bool IsUnderParent(BoulderFamilyMember member, Dictionary<Guid, BoulderFamilyMember> byId) =>
        member is { ParentId: { } parentId, IsDraft: false, IsArchived: false, IsHistoric: false }
        && byId.TryGetValue(parentId, out var parent)
        && parent is { IsDraft: false, IsArchived: false, IsHistoric: false };

    private static BoulderFamilyRow RowOf(BoulderFamilyMember head, List<BoulderFamilyMember> variants)
    {
        var oneLap = variants.Select(v => v.Grade).Prepend(head.Grade).ToList();
        var grades = oneLap.Concat(variants.Prepend(head).SelectMany(m => m.LapGrades ?? [])).ToList();
        var scores = oneLap.Select(g => GradeScoring.GetScore(g, false)).Where(s => s > 0).ToList();
        return new BoulderFamilyRow(
            variants.Count,
            GradeRange(grades),
            scores.Count > 0 ? scores.Min() : 0,
            grades,
            variants.Select(v => v.Name).ToList(),
            variants.Aggregate(head.Styles, (styles, v) => styles | v.Styles),
            variants.Select(v => v.Id).ToList(),
            variants.Aggregate(head.HoldTypes, (types, v) => types | v.HoldTypes),
            CircuitTag(head, variants),
            CircuitVariants(variants));
    }

    private static string? CircuitTag(BoulderFamilyMember head, List<BoulderFamilyMember> variants)
    {
        if (head.LapGrades is { Count: > 0 })
        {
            return "circuit";
        }

        var names = CircuitVariants(variants);
        return names.Count switch
        {
            0 => null,
            1 => $"circuit: {names[0]}",
            _ => $"{names.Count} circuit variants",
        };
    }

    private static List<string> CircuitVariants(List<BoulderFamilyMember> variants) =>
        variants.Where(v => v.LapGrades is { Count: > 0 }).Select(v => v.Name).ToList();
}
