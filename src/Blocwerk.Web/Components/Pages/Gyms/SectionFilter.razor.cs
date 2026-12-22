// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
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

    // As the rows show them, the easiest first.
    private IReadOnlyList<string> Grades => Boulders.Where(b => Place(b) >= 0).OrderBy(Place).Select(Label).Distinct().ToList();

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

    // The place on the Font scale, whatever the grade is stored as; -1 without one that is known.
    private static int Place(SectionBoulderView b) =>
        b.Grade is { } grade ? Array.IndexOf(GradeScale.FontGrades, GradeScale.IsFont(grade) == true ? grade : GradeScale.ToFont(grade)) : -1;

    private string Label(SectionBoulderView b) => GradeScale.Display(b.Grade!, PreferFont);

    // By what the rows show: "V5" to "V5" takes both Font grades that read as V5.
    private Task ChangedAsync()
    {
        var grades = Grades.ToList();
        var (low, high) = (string.IsNullOrEmpty(from) ? -1 : grades.IndexOf(from), string.IsNullOrEmpty(to) ? int.MaxValue : grades.IndexOf(to));
        var all = low < 0 && high == int.MaxValue;
        return OnChanged.InvokeAsync(Boulders
            .Where(b => (color is null || b.HoldColor == color) && (all || (Place(b) >= 0 && grades.IndexOf(Label(b)) is var at && at >= low && at <= high)))
            .ToList());
    }
}
