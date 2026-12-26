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

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    // The floor asked for, else the marked section's, else the first with something drawn.
    private GymMapFloor? Shown =>
        Map.Floors.FirstOrDefault(f => Guid.TryParse(Floor, out var id) && f.Id == id)
        ?? Map.Floors.FirstOrDefault(f => f.Sections.Any(s => s.Id == Marked))
        ?? Map.Floors.FirstOrDefault(GymMapPart.IsDrawn);

    private static string Points(IReadOnlyList<GymMapPoint> points) =>
        string.Join(' ', points.Select(p => $"{SvgWords.Number(p.X)},{SvgWords.Number(p.Y)}"));

    private static string Number(double value) => SvgWords.Number(value);

    // A quarter of a dot, clockwise from the top, as gym-map-dots.js draws them.
    private static string Quarter(double x, double y, double r, int index)
    {
        (double X, double Y)[] rim = [(x, y - r), (x + r, y), (x, y + r), (x - r, y)];
        var (from, to) = (rim[index], rim[(index + 1) % rim.Length]);
        return $"M{Number(x)} {Number(y)}L{Number(from.X)} {Number(from.Y)}A{Number(r)} {Number(r)} 0 0 1 {Number(to.X)} {Number(to.Y)}Z";
    }

    private string Href(Guid section) => $"/public/gyms/{GymId}/sections/{section}";

    private IEnumerable<(GymMapSection Drawn, GymSectionCard Card)> On(GymMapFloor floor) =>
        from drawn in floor.Sections
        join card in Sections on drawn.Id equals card.Id
        select (drawn, card);

    // Only on the floor of the marked section, and only a place inside it as it is drawn now.
    private IEnumerable<PublicSectionBoulder> DotsOn(GymMapFloor floor) =>
        from section in floor.Sections
        where section.Id == Marked
        from boulder in Dots
        where boulder.Place is { } at && GymMapShape.Contains(section.Points, at.X, at.Y)
        select boulder;
}
