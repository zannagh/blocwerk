// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Public;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>A gym's published map drawn by the server: floors are links, sections lead to their pages.</summary>
public partial class PublicGymMap
{
    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    [Parameter]
    [EditorRequired]
    public GymMapDocument Map { get; set; } = null!;

    [Parameter]
    [EditorRequired]
    public IReadOnlyList<GymSectionCard> Sections { get; set; } = [];

    /// <summary>Gets or sets the page the floor links stay on.</summary>
    [Parameter]
    [EditorRequired]
    public string Page { get; set; } = string.Empty;

    /// <summary>Gets or sets the floor asked for in the address.</summary>
    [Parameter]
    public string? Floor { get; set; }

    /// <summary>Gets or sets the section of the page, outlined.</summary>
    [Parameter]
    public Guid? Marked { get; set; }

    [Parameter]
    public IReadOnlyList<PublicSectionBoulder> Dots { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether only the marked section and a little around it is drawn, its dots as links.</summary>
    [Parameter]
    public bool Crop { get; set; }

    /// <summary>Gets or sets a value indicating whether the dots of every section show, not those of the marked one: the whole floor's map.</summary>
    [Parameter]
    public bool Everywhere { get; set; }

    internal static bool Draws(GymMapDocument map, Guid section) =>
        map.Floors.SelectMany(f => f.Sections).Any(s => s.Id == section && s.Points is not null);

    // A visitor has no scale of their own.
    private static GradeReader Reads => new(Font: true);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    // The floor asked for, else the marked section's, else the first with something drawn.
    private GymMapFloor? Shown =>
        Map.Floors.FirstOrDefault(f => Guid.TryParse(Floor, out var id) && f.Id == id)
        ?? Map.Floors.FirstOrDefault(f => f.Sections.Any(s => s.Id == Marked))
        ?? Map.Floors.FirstOrDefault(GymMapPart.IsDrawn);

    private static string Points(IReadOnlyList<GymMapPoint> points) =>
        string.Join(' ', points.Select(p => $"{SvgWords.Number(p.X)},{SvgWords.Number(p.Y)}"));

    private static string Number(double value) => SvgWords.Number(value);

    private static string BoxOf(IReadOnlyList<GymMapPoint> points) =>
        string.Join(' ', new[] { points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y) }.Select(Number));

    private static double BoxArea(IReadOnlyList<GymMapPoint> points) =>
        (points.Max(p => p.X) - points.Min(p => p.X)) * (points.Max(p => p.Y) - points.Min(p => p.Y));

    private static string WholeBox(GymMapFloor floor) => $"-0.5 -0.5 {Number(floor.Width + 1)} {Number(floor.Height + 1)}";

    private static bool Inside(GymMapSection section, PublicSectionBoulder boulder) =>
        boulder.Place is { } at && GymMapShape.Contains(section.Points, at.X, at.Y);

    private MapCrop? CropOf(GymMapFloor floor) =>
        Crop && floor.Sections.FirstOrDefault(s => s.Id == Marked)?.Points is { } shape ? MapCrop.Around(shape) : null;

    private string Label(GymMapFloor floor) =>
        Crop && Sections.FirstOrDefault(c => c.Id == Marked) is { } card
            ? SectionMap.Label(card.Name, DotsOn(floor).Any())
            : $"Map of {floor.Name}";

    private string Href(Guid section) => $"/public/gyms/{GymId}/sections/{section}";

    private IEnumerable<(GymMapSection Drawn, GymSectionCard Card)> On(GymMapFloor floor) =>
        from drawn in floor.Sections
        join card in Sections on drawn.Id equals card.Id
        select (drawn, card);

    // Only on the floor of the marked section, and only a place inside it as it is drawn now.
    private IEnumerable<PublicSectionBoulder> DotsOn(GymMapFloor floor) =>
        from section in floor.Sections
        where Everywhere || section.Id == Marked
        from boulder in Dots
        where Inside(section, boulder)
        select boulder;
}
