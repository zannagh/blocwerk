// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>One style or one hold type a gym's boulders can be filtered to. Exactly one of the two is set.</summary>
/// <param name="Style">The style, or none.</param>
/// <param name="HoldType">The hold type, or none.</param>
public sealed record SectionTag(BoulderStyle Style, BoulderHoldType HoldType)
{
    /// <summary>Every one there is: the styles first, each in its fixed order.</summary>
    public static readonly IReadOnlyList<SectionTag> All =
    [
        .. BoulderStyles.All.Select(s => new SectionTag(s, BoulderHoldType.None)),
        .. BoulderHoldTypes.All.Select(t => new SectionTag(BoulderStyle.None, t)),
    ];

    /// <summary>Gets a value indicating whether this is a style, else a hold type.</summary>
    public bool IsStyle => Style != BoulderStyle.None;

    /// <summary>Gets its name.</summary>
    public string Label => IsStyle ? BoulderStyles.Label(Style) : BoulderHoldTypes.Label(HoldType);

    /// <summary>Gets its value in an address. No style is called like a hold type.</summary>
    public string Slug => IsStyle ? BoulderStyles.Slug(Style) : BoulderHoldTypes.Slug(HoldType);

    /// <summary>The ones that at least one of these boulders has, by the gym's word or by a vote.</summary>
    public static IReadOnlyList<SectionTag> Offered(IEnumerable<SectionBoulderTags?> boulders)
    {
        var all = boulders.ToList();
        return [.. All.Where(tag => all.Any(tag.Has))];
    }

    /// <summary>The offered one an address names, or null.</summary>
    public static SectionTag? FromSlug(string? slug, IReadOnlyList<SectionTag> offered) => offered.FirstOrDefault(t => t.Slug == slug);

    /// <summary>Whether the gym said this of a boulder.</summary>
    public bool NamedByGym(SectionBoulderTags? tags) =>
        tags is not null && (IsStyle ? tags.Styles.HasFlag(Style) : tags.HoldTypes.HasFlag(HoldType));

    /// <summary>How many climbers said it of a boulder; none where the gym did, which is not counted.</summary>
    public int Climbers(SectionBoulderTags? tags) =>
        (IsStyle
            ? tags?.VotedStyles.FirstOrDefault(v => v.Style == Style)?.Count
            : tags?.VotedHoldTypes.FirstOrDefault(v => v.HoldType == HoldType)?.Count) ?? 0;

    /// <summary>Whether a boulder has it at all.</summary>
    public bool Has(SectionBoulderTags? tags) => NamedByGym(tags) || Climbers(tags) > 0;

    /// <summary>The boulders that have it, in <see cref="SectionTagOrder"/>'s order.</summary>
    /// <param name="boulders">The boulders, newest set first.</param>
    /// <param name="tags">The tags of one.</param>
    public IReadOnlyList<T> Order<T>(IEnumerable<T> boulders, Func<T, SectionBoulderTags?> tags) =>
        IsStyle ? SectionTagOrder.ByStyle(boulders, tags, Style) : SectionTagOrder.ByHoldType(boulders, tags, HoldType);
}
