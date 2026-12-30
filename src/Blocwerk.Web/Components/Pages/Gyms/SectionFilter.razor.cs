// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The filter of a section's boulders: one hold colour, the easiest and hardest grade in the reader's scale or the gym's level, and one style or hold type.</summary>
public partial class SectionFilter
{
    private string? color;
    private string? from;
    private string? to;
    private SectionTag? like;

    /// <summary>Gets or sets all boulders of the list.</summary>
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<SectionBoulderView> Boulders { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether grades are shown on the Font scale, else on the V scale.</summary>
    [Parameter]
    public bool PreferFont { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the reader sees the gym's levels, else grades on their scale.</summary>
    [Parameter]
    public bool SeesLevels { get; set; } = true;

    /// <summary>Gets or sets what is told the boulders that are left, in the order of the list, and the picked style or hold type.</summary>
    [Parameter]
    public EventCallback<(IReadOnlyList<SectionBoulderView> Boulders, SectionTag? Like)> OnChanged { get; set; }

    private IReadOnlyList<string> Colors => SectionColors.Keys.Where(key => Boulders.Any(b => b.HoldColor == key)).ToList();

    private ShownGrades Shown => new(Boulders.Select(b => (b.Grade, b.Level)), new GradeReader(PreferFont, SeesLevels));

    private IReadOnlyList<SectionTag> Offered => SectionTag.Offered(Boulders.Select(b => b.Tags));

    /// <summary>Picks a colour, or takes it back when it was picked.</summary>
    internal Task PickAsync(string key)
    {
        color = color == key ? null : key;
        return ChangedAsync();
    }

    /// <summary>Sets the easiest grade; empty for any.</summary>
    internal Task FromAsync(string? grade)
    {
        from = grade;
        return ChangedAsync();
    }

    /// <summary>Sets the hardest grade; empty for any.</summary>
    internal Task ToAsync(string? grade)
    {
        to = grade;
        return ChangedAsync();
    }

    /// <summary>Picks one style or hold type; null for any.</summary>
    internal Task LikeAsync(SectionTag? tag)
    {
        like = tag;
        return ChangedAsync();
    }

    private Task ChangedAsync()
    {
        var shown = Shown;
        var left = Boulders.Where(b => (color is null || b.HoldColor == color) && shown.Within(b.Grade, b.Level, from, to) && like?.Has(b.Tags) != false);
        return OnChanged.InvokeAsync((left.ToList(), like));
    }
}
