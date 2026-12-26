// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// The order of a filter by one style or hold type: first the boulders the gym named, then by how many climbers named it.
/// Boulders that are equal keep the order they came in, so give them the newest set first, as the lists sort.
/// </summary>
public static class SectionTagOrder
{
    /// <summary>The boulders that have <paramref name="style"/>, in the filter's order.</summary>
    /// <typeparam name="T">The boulder as its list holds it.</typeparam>
    /// <param name="boulders">The boulders, newest set first.</param>
    /// <param name="tags">The tags of one.</param>
    /// <param name="style">A single style.</param>
    public static IReadOnlyList<T> ByStyle<T>(IEnumerable<T> boulders, Func<T, SectionBoulderTags?> tags, BoulderStyle style) =>
        Sort(boulders, b => tags(b) is not { } t ? 0
            : t.Styles.HasFlag(style) ? int.MaxValue
            : t.VotedStyles.FirstOrDefault(v => v.Style == style)?.Count ?? 0);

    /// <summary>The boulders that have <paramref name="holdType"/>, in the filter's order.</summary>
    /// <typeparam name="T">The boulder as its list holds it.</typeparam>
    /// <param name="boulders">The boulders, newest set first.</param>
    /// <param name="tags">The tags of one.</param>
    /// <param name="holdType">A single hold type.</param>
    public static IReadOnlyList<T> ByHoldType<T>(IEnumerable<T> boulders, Func<T, SectionBoulderTags?> tags, BoulderHoldType holdType) =>
        Sort(boulders, b => tags(b) is not { } t ? 0
            : t.HoldTypes.HasFlag(holdType) ? int.MaxValue
            : t.VotedHoldTypes.FirstOrDefault(v => v.HoldType == holdType)?.Count ?? 0);

    private static List<T> Sort<T>(IEnumerable<T> boulders, Func<T, int> rank) =>
        boulders.Select(b => (Boulder: b, Rank: rank(b))).Where(x => x.Rank > 0).OrderByDescending(x => x.Rank).Select(x => x.Boulder).ToList();
}
