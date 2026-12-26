// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The picture on a section's page. It reads the map itself, so that the list never waits for it.</summary>
public partial class SectionMap
{
    private SectionSpot? spot;
    private bool asked;
    private bool broken;

    /// <summary>Gets or sets the gym.</summary>
    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets the section with all its boulders.</summary>
    [Parameter]
    [EditorRequired]
    public SectionBoulderList Section { get; set; } = null!;

    /// <summary>Gets or sets the boulders the page's filter leaves.</summary>
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<SectionBoulderView> Shown { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether grades are shown on the Font scale.</summary>
    [Parameter]
    public bool PreferFont { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the page shows the archive.</summary>
    [Parameter]
    public bool Archive { get; set; }

    [Inject]
    private IGymMapService Maps { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private ILogger<SectionMap> Log { get; set; } = null!;

    private int Unplaced => Section.Boulders.Count(b => !b.IsTakenDown && b.Place is null);

    internal static bool Shows(bool archive, SectionBoulderList section, SectionSpot? spot) =>
        !archive && !section.IsArchived && spot is not null;

    /// <summary>What the picture is called, for the visitors' too.</summary>
    internal static string Label(string section, bool hasDots) =>
        hasDots ? $"Map of {section} with its boulders. The list below has them all." : $"Map of {section} and what is around it.";

    internal void Open(Guid boulder) => Navigation.NavigateTo(SectionBoulderPage.Href(GymId, boulder));

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        if (asked || Archive || Section.IsArchived)
        {
            return;
        }

        asked = true;
        spot = await SectionSpot.ReadAsync(Maps, GymId, Section.SectionId, Log);
    }
}
