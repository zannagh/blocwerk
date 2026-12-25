// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The filter of a section's boulders: one hold colour, and the easiest and hardest grade, in the reader's scale.</summary>
public partial class SectionFilter
{
    private string? color;
    private string? from;
    private string? to;

    /// <summary>Gets or sets all boulders of the list.</summary>
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<SectionBoulderView> Boulders { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether grades are shown on the Font scale, else on the V scale.</summary>
    [Parameter]
    public bool PreferFont { get; set; } = true;

    /// <summary>Gets or sets what is told the boulders that are left, in the order of the list.</summary>
    [Parameter]
    public EventCallback<IReadOnlyList<SectionBoulderView>> OnChanged { get; set; }

    private IReadOnlyList<string> Colors => SectionColors.Keys.Where(key => Boulders.Any(b => b.HoldColor == key)).ToList();

    private ShownGrades Shown => new(Boulders.Select(b => b.Grade), PreferFont);

    private IReadOnlyList<string> Grades => Shown.All;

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

    private Task ChangedAsync()
    {
        var shown = Shown;
        return OnChanged.InvokeAsync(Boulders.Where(b => (color is null || b.HoldColor == color) && shown.Within(b.Grade, from, to)).ToList());
    }
}
