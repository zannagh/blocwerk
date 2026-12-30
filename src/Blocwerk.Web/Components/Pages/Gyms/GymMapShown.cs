// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>What a gym's map, its card and its list of sections show right now: <see cref="GymMapPart"/> holds it, they read it.</summary>
public sealed record GymMapShown
{
    /// <summary>Gets the gym.</summary>
    public required Guid GymId { get; init; }

    /// <summary>Gets the published map.</summary>
    public required GymMapDocument Map { get; init; }

    /// <summary>Gets the floor that shows.</summary>
    public required GymMapFloor Floor { get; init; }

    /// <summary>Gets the gym's open sections.</summary>
    public required IReadOnlyList<GymSectionCard> Sections { get; init; }

    /// <summary>Gets the day the ages count from.</summary>
    public required DateOnly Today { get; init; }

    /// <summary>Gets the gym as it was on a past session's day; null for the gym as it is now.</summary>
    public PastGymView? Past { get; init; }

    /// <summary>Gets the opened section, or null.</summary>
    public GymSectionCard? Open { get; init; }

    /// <summary>Gets the tapped boulder, or null.</summary>
    public GymMapBoulder? Tapped { get; init; }

    /// <summary>Gets how the reader sees grades.</summary>
    internal GradeReader Reads { get; init; } = new(Font: true);

    /// <summary>Gets a value indicating whether climbs can be logged here.</summary>
    public bool Loggable { get; init; }

    /// <summary>Gets the filter.</summary>
    public required GymMapFilter Filter { get; init; }

    /// <summary>Gets a value indicating whether the filter's pickers show.</summary>
    public bool Filtering { get; init; }

    /// <summary>Gets the grades there are to filter by.</summary>
    public required ShownGrades Grades { get; init; }

    /// <summary>Gets the hold colours there are to filter by.</summary>
    public required IReadOnlyList<string> Colors { get; init; }

    /// <summary>Gets the styles and hold types there are to filter by.</summary>
    public required IReadOnlyList<SectionTag> Tags { get; init; }

    /// <summary>Gets every boulder by its section.</summary>
    public required ILookup<Guid, GymMapBoulder> Standing { get; init; }

    /// <summary>Gets the boulders the filter leaves, by their section.</summary>
    public required ILookup<Guid, GymMapBoulder> Matching { get; init; }

    /// <summary>Gets the sections there are to show, the latest set first: while a filter is set, only those with a match.</summary>
    public IReadOnlyList<GymSectionCard> Listed => Sorted(Sections.Where(c => !Filter.IsSet || Matching[c.Id].Any()));

    /// <summary>Gets how many boulders the filter leaves in the gym.</summary>
    public int MatchCount => Matching.Sum(s => s.Count());

    /// <summary>How many boulders the filter leaves on a floor.</summary>
    /// <param name="floor">The floor.</param>
    /// <returns>Their number.</returns>
    public int MatchingOn(GymMapFloor floor) => floor.Sections.Sum(s => Matching[s.Id].Count());

    /// <summary>What a boulder is called.</summary>
    /// <param name="boulder">The boulder.</param>
    /// <returns>Its name, or its colour where it has none.</returns>
    public static string TitleOf(GymMapBoulder boulder) =>
        string.IsNullOrWhiteSpace(boulder.Name) ? $"A {boulder.HoldColor ?? "boulder"} boulder" : boulder.Name;

    /// <summary>The floor a section stands on, or null.</summary>
    /// <param name="section">The section.</param>
    /// <returns>The floor.</returns>
    public GymMapFloor? FloorOf(Guid section) => Map.Floors.FirstOrDefault(f => f.Sections.Any(s => s.Id == section));

    /// <summary>The line under a boulder's name: the section it stands in.</summary>
    /// <param name="boulder">The boulder.</param>
    /// <returns>The section's name.</returns>
    public string? MetaOf(GymMapBoulder boulder) => Sections.FirstOrDefault(c => c.Id == boulder.SectionId)?.Name;

    /// <summary>A boulder's grade as the reader sees it.</summary>
    /// <param name="boulder">The boulder.</param>
    /// <returns>The grade, or null.</returns>
    public string? GradeOf(GymMapBoulder boulder) => Reads.Of(boulder.Grade, boulder.Level);

    private static List<GymSectionCard> Sorted(IEnumerable<GymSectionCard> cards) =>
        [.. cards.OrderByDescending(c => c.LastSet ?? DateOnly.MinValue).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)];
}
