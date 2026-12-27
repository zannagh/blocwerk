// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Holds;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The gym's boulders on the map: their dots and the filter, which stands in the address too.</summary>
public partial class GymMapPart
{
    // As .hold-dot-several shows them.
    internal static readonly string[] SeveralFill = ["#cc3333", "#e6c800", "#33aa44", "#3366dd"];

    private GymMapFilter filter = GymMapFilter.None;
    private ShownGrades grades = new([], true);
    private IReadOnlyList<string> colors = [];
    private ILookup<Guid, GymMapBoulder> standing = Array.Empty<GymMapBoulder>().ToLookup(b => b.SectionId);
    private ILookup<Guid, GymMapBoulder> matching = Array.Empty<GymMapBoulder>().ToLookup(b => b.SectionId);
    private IReadOnlyList<SectionTag> tags = [];
    private bool? scale;

    // The sheet shows the filter's pickers.
    private bool filtering;

    /// <summary>Gets or sets every boulder of the open sections; null when they could not be read: no dots and no filter then.</summary>
    [Parameter]
    public IReadOnlyList<GymMapBoulder>? OnMap { get; set; }

    /// <summary>Called by gym-map.js: a dot was tapped. Its section goes into the address first, for the way back.</summary>
    [JSInvokable]
    public Task BoulderTapped(Guid id) => InvokeAsync(async () =>
    {
        if (OnMap?.FirstOrDefault(b => b.Id == id) is not { } boulder)
        {
            return;
        }

        if (Sections.FirstOrDefault(c => c.Id == boulder.SectionId) is { } card)
        {
            Open(card);
            await WriteAddressAsync();
        }

        Navigation.NavigateTo(SectionBoulderPage.Href(GymId, id));
    });

    internal void Narrow(GymMapFilter to)
    {
        (filter, stale) = (to, true);
        Match();
        _ = InvokeAsync(() => RememberAsync(to));
    }

    internal void ToggleFiltering() => (filtering, stale) = (!filtering, true);

    /// <summary>The dots of a floor: only boulders whose place lies inside their section as it is drawn now.</summary>
    internal IEnumerable<GymMapDot> Dots(GymMapFloor shown) =>
        from section in shown.Sections
        from boulder in matching[section.Id]
        where boulder.Place is { } at && GymMapShape.Contains(section.Points, at.X, at.Y)
        select new GymMapDot(
            boulder.Id,
            section.Id,
            [boulder.Place!.X, boulder.Place!.Y],
            boulder.HoldColor == SectionColors.Several ? SeveralFill : [HoldPalette.Hex(boulder.HoldColor)],
            boulder.Grade is { } grade ? GradeScale.Display(grade, PreferFont) : null,
            SectionDot.ChecksOf(boulder.Best),
            filter.Like is { } like && !like.NamedByGym(boulder.Tags));

    private bool Filterable => colors.Count > 0 || grades.All.Count > 0 || tags.Count > 0;

    private int Matching => matching.Sum(s => s.Count());

    private int MatchingOn(GymMapFloor shown) => shown.Sections.Sum(s => matching[s.Id].Count());

    // The grades' names change with the reader's scale: a range picked in the other one is let go.
    protected override void OnParametersSet()
    {
        var all = OnMap ?? [];
        grades = new ShownGrades(all.Select(b => b.Grade), PreferFont);
        colors = [.. SectionColors.Keys.Where(key => all.Any(b => b.HoldColor == key))];
        tags = SectionTag.Offered(all.Select(b => b.Tags));
        if (scale is { } before && before != PreferFont)
        {
            (filter, stale) = (filter with { From = null, To = null }, true);
        }

        scale = PreferFont;
        standing = all.ToLookup(b => b.SectionId);
        Match();
    }

    private void Match() => matching = (OnMap ?? []).Where(b => filter.Matches(b.HoldColor, b.Grade, b.Tags, grades)).ToLookup(b => b.SectionId);

    private void ReadFilter(Func<string, string?> query)
    {
        if (OnMap is null)
        {
            return;
        }

        var offered = new ShownGrades(OnMap.Select(b => b.Grade), PreferFont);
        filter = GymMapFilter.Read(
            query("color"),
            query("from"),
            query("to"),
            [.. SectionColors.Keys.Where(key => OnMap.Any(b => b.HoldColor == key))],
            offered,
            query("like"),
            SectionTag.Offered(OnMap.Select(b => b.Tags)));
    }

    // The boulders of an open section's list that the filter leaves; null while nothing is filtered.
    private Func<SectionBoulderView, bool>? Match(bool set) => set ? b => filter.Matches(b.HoldColor, b.Grade, b.Tags, grades) : null;
}
