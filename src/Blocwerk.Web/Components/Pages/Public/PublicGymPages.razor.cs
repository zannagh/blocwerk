// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Public;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>The three pages of one gym for a visitor. All it shows was read by <see cref="PublicGymsPage"/>.</summary>
public partial class PublicGymPages
{
    // As many dates as the plan shows before "Show all".
    private const int Shortest = 3;

    private static readonly ILookup<Guid, GymMapBoulder> Unread = Array.Empty<GymMapBoulder>().ToLookup(b => b.SectionId);

    /// <summary>Gets or sets the gym.</summary>
    [Parameter]
    [EditorRequired]
    public GymView Gym { get; set; } = null!;

    /// <summary>Gets or sets its sections and map.</summary>
    [Parameter]
    [EditorRequired]
    public PublicGymDetail Detail { get; set; } = null!;

    /// <summary>Gets or sets the boulders on its map.</summary>
    [Parameter]
    public IReadOnlyList<PublicSectionBoulder> Dots { get; set; } = [];

    /// <summary>Gets or sets its public walls.</summary>
    [Parameter]
    public IReadOnlyList<PublicWallListItem> Walls { get; set; } = [];

    /// <summary>Gets or sets the way to sign in that comes back here.</summary>
    [Parameter]
    [EditorRequired]
    public string Login { get; set; } = string.Empty;

    /// <summary>Gets or sets the floor the address asks for.</summary>
    [Parameter]
    public string? Floor { get; set; }

    /// <summary>Gets or sets the page the address asks for: info, list, or none for the one it opens on.</summary>
    [Parameter]
    public string? View { get; set; }

    // As for members: a map with nothing drawn on it is none.
    private GymMapDocument? Map => Detail.Map is { } map && map.Floors.Any(GymMapPart.IsDrawn) ? map : null;

    private bool HasMap => Map is not null;

    private int First => View == "info" ? 0 : View == "list" && HasMap ? 2 : 1;

    private IEnumerable<(string Name, int Index)> Names => (HasMap ? new[] { "Info", "Map", "Sections" } : ["Info", "Sections"]).Select((name, i) => (name, i));

    private List<GymSectionCard> Planned => [.. Detail.Sections.Where(s => s.NextReset is not null).OrderBy(s => s.NextReset).ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)];

    private GymMapShown Shown => new()
    {
        GymId = Gym.Id,
        Map = Map ?? GymMapPart.NoMap,
        Floor = (Map ?? GymMapPart.NoMap).Floors[0],
        Sections = Detail.Sections,
        Today = DateOnly.FromDateTime(DateTime.UtcNow),
        Filter = GymMapFilter.None,
        Grades = new ShownGrades([], new GradeReader(Font: true)),
        Colors = [],
        Tags = [],
        Standing = Unread,
        Matching = Unread,
    };

    // With the page's own path: the base address would make a bare fragment one of the start page's.
    private string PageHref(int index) => $"/public/gyms/{Gym.Id}#gym-page-{index}";

    private string SectionHref(Guid section) => $"/public/gyms/{Gym.Id}/sections/{section}";
}
