// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The picture on a section's page.</summary>
public partial class SectionMap
{
    private bool broken;

    /// <summary>Gets or sets the gym.</summary>
    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets the section with all its boulders.</summary>
    [Parameter]
    [EditorRequired]
    public SectionBoulderList Section { get; set; } = null!;

    /// <summary>Gets or sets the section on the published map, or null when it is not drawn there.</summary>
    [Parameter]
    public SectionSpot? Spot { get; set; }

    /// <summary>Gets or sets the boulders the page's filter leaves.</summary>
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<SectionBoulderView> Shown { get; set; } = [];

    /// <summary>Gets or sets the style or hold type the filter has, or null.</summary>
    [Parameter]
    public SectionTag? Like { get; set; }

    /// <summary>Gets or sets a value indicating whether grades are shown on the Font scale.</summary>
    [Parameter]
    public bool PreferFont { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the reader sees the gym's levels, else grades on their scale.</summary>
    [Parameter]
    public bool SeesLevels { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the page shows the archive.</summary>
    [Parameter]
    public bool Archive { get; set; }

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    private int Unplaced => Section.Boulders.Count(b => !b.IsTakenDown && b.Place is null);

    /// <summary>Whether the map is worth reading for this page.</summary>
    internal static bool Wants(bool archive, SectionBoulderList section) => !archive && !section.IsArchived;

    internal static bool Shows(bool archive, SectionBoulderList section, SectionSpot? spot) => Wants(archive, section) && spot is not null;

    /// <summary>What the picture is called, for the visitors' too.</summary>
    internal static string Label(string section, bool hasDots) =>
        hasDots ? $"Map of {section} with its boulders. The list below has them all." : $"Map of {section} and what is around it.";

    internal void Open(Guid boulder) => Navigation.NavigateTo(SectionBoulderPage.Href(GymId, boulder));
}
