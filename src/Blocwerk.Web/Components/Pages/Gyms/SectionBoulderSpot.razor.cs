// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The floor around a boulder's section with a dot where it stands. It keeps no place itself: the form does.</summary>
public partial class SectionBoulderSpot
{
    // The script did not load: the form works on without the map.
    private bool broken;

    /// <summary>Gets or sets the section on its floor.</summary>
    [Parameter]
    [EditorRequired]
    public SectionSpot Spot { get; set; } = null!;

    /// <summary>Gets or sets the key of the colour picked, or null.</summary>
    [Parameter]
    public string? Color { get; set; }

    /// <summary>Gets or sets the place, or null.</summary>
    [Parameter]
    public SectionBoulderPlace? Place { get; set; }

    /// <summary>Gets or sets what is called with a new place, or with null when it is taken off.</summary>
    [Parameter]
    public EventCallback<SectionBoulderPlace?> PlaceChanged { get; set; }

    /// <summary>Gets or sets a value indicating whether something is being saved.</summary>
    [Parameter]
    public bool Busy { get; set; }

    /// <summary>Gets or sets the section's other boulders.</summary>
    [Parameter]
    public IReadOnlyList<SectionBoulderView> Others { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether grades are shown on the Font scale.</summary>
    [Parameter]
    public bool PreferFont { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the reader sees the gym's levels, else grades on their scale.</summary>
    [Parameter]
    public bool SeesLevels { get; set; } = true;

    /// <summary>A spot inside the section was tapped.</summary>
    internal Task SpotTapped(double x, double y) =>
        Busy ? Task.CompletedTask : PlaceChanged.InvokeAsync(new SectionBoulderPlace(x, y));

    internal Task TakeOffAsync() => PlaceChanged.InvokeAsync(null);

    // What the mark is filled with: grey while no colour is picked.
    private static string[] Fills(string? key) => key is null ? ["#9a9a9a"] : SectionDot.Fills(key);
}
