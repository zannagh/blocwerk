// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>A section's name in a pill, the number of its boulders under it, as the script sizes and fades them with the zoom.</summary>
public partial class PublicSectionPill
{
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<string> Lines { get; set; } = [];

    [Parameter]
    public double X { get; set; }

    [Parameter]
    public double Y { get; set; }

    /// <summary>Gets or sets the font size of the name, in floor units.</summary>
    [Parameter]
    [EditorRequired]
    public double Size { get; set; }

    /// <summary>Gets or sets the words under the name, or null for none.</summary>
    [Parameter]
    public string? Count { get; set; }

    /// <summary>Gets or sets a value indicating whether the size on screen is the one of the whole floor.</summary>
    [Parameter]
    public bool AtWhole { get; set; }

    /// <summary>Gets or sets the size of the section's box, in floor units squared: the script gives the larger section's pill its place first.</summary>
    [Parameter]
    public double Area { get; set; }

    /// <summary>Gets or sets the section's box as "x y u v" in floor units: the script keeps the pill, and its number, in or beside it.</summary>
    [Parameter]
    public string? Box { get; set; }

    /// <summary>Gets or sets the section's shape as "x,y x,y ..." in floor units: the script keeps the pill within half its height of it.</summary>
    [Parameter]
    public string? Shape { get; set; }
}
