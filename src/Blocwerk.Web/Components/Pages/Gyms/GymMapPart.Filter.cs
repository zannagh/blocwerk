// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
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
    private ShownGrades grades = new([], new GradeReader(Font: true));
    private IReadOnlyList<string> colors = [];
    private ILookup<Guid, GymMapBoulder> standing = Array.Empty<GymMapBoulder>().ToLookup(b => b.SectionId);
    private ILookup<Guid, GymMapBoulder> matching = Array.Empty<GymMapBoulder>().ToLookup(b => b.SectionId);
    private IReadOnlyList<SectionTag> tags = [];
    private string? scale;
    private IReadOnlyList<GymMapBoulder>? drawnFrom;

    // The sheet shows the filter's pickers.
    private bool filtering;

    // A level of the range is not here any more: that end was cleared, and the sheet says so until the next pick or its OK.
    private bool levelGone;

    /// <summary>Gets or sets every boulder of the open sections; null when they could not be read: no dots and no filter then.</summary>
    [Parameter]
    public IReadOnlyList<GymMapBoulder>? OnMap { get; set; }

    internal void Narrow(GymMapFilter to)
    {
        (filter, levelGone, stale) = (to, false, true);
        Match();
        if (tapped is { } open && !matching[open.SectionId].Contains(open))
        {
            tapped = null;
        }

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
            Reads.OnDot(boulder.Grade, boulder.Level, cutsPlain: true),
            SectionDot.ChecksOf(boulder.Best),
            filter.Like is { } like && !like.NamedByGym(boulder.Tags));

    private GradeReader Reads => new(PreferFont, SeesLevels);

    private bool Filterable => OnMap is not null && (colors.Count > 0 || grades.All.Count > 0 || tags.Count > 0);

    private int Matching => matching.Sum(s => s.Count());

    private int MatchingOn(GymMapFloor shown) => shown.Sections.Sum(s => matching[s.Id].Count());

    // The grades' names change with the reader's scale and with the gym's levels: a range picked among the others is let go.
    // While the boulders could not be read again, the range keeps the names it was picked by.
    protected override void OnParametersSet()
    {
        var all = OnMap ?? [];
        stale |= !ReferenceEquals(drawnFrom, OnMap);
        drawnFrom = OnMap;
        if (OnMap is not null)
        {
            grades = GradesOf(OnMap);
            FollowLevels();
        }

        colors = [.. SectionColors.Keys.Where(key => all.Any(b => b.HoldColor == key))];
        tags = SectionTag.Offered(all.Select(b => b.Tags));
        if (OnMap is not null && grades.All.Count > 0)
        {
            if (scale is { } before && before != grades.Scale)
            {
                (filter, stale) = (filter with { From = null, To = null }, true);
            }

            scale = grades.Scale;
        }

        standing = all.ToLookup(b => b.SectionId);
        Match();
    }

    private string LevelGoneNote => grades.ByLevel || grades.All.Count == 0
        ? "Your filter no longer fits this gym: no boulder here has the level you picked. That end is open now."
        : "The boulders show plain grades now, so the level in your filter does not count. That end is open now.";

    // A picked level stays picked under a new name, and is let go once no boulder here has it.
    private void FollowLevels()
    {
        string? Still(string? end) => GymFilterMemory.IsLevel(end) ? grades.Find(end) : end;
        var (from, to) = (Still(filter.From), Still(filter.To));
        if (from != filter.From || to != filter.To)
        {
            levelGone |= (from is null && filter.From is not null) || (to is null && filter.To is not null);
            (filter, stale) = ((filter with { From = from }).Hardest(to, grades), true);
        }
    }

    private ShownGrades GradesOf(IEnumerable<GymMapBoulder> boulders) => new(boulders.Select(b => (b.Grade, b.Level)), Reads);

    private void Match() => matching = (OnMap ?? []).Where(b => filter.Matches(b.HoldColor, b.Grade, b.Level, b.Tags, grades)).ToLookup(b => b.SectionId);

    private void ReadFilter(Func<string, string?> query)
    {
        if (OnMap is null)
        {
            return;
        }

        var offered = GradesOf(OnMap);
        filter = GymMapFilter.Read(
            query("color"),
            query("from"),
            query("to"),
            [.. SectionColors.Keys.Where(key => OnMap.Any(b => b.HoldColor == key))],
            offered,
            query("like"),
            SectionTag.Offered(OnMap.Select(b => b.Tags)));
        levelGone = new[] { query("from"), query("to") }.Any(end => GymFilterMemory.IsLevel(end) && offered.Find(end) is null);
    }

    // The boulders of an open section's list that the filter leaves; null while nothing is filtered.
    private Func<SectionBoulderView, bool>? Match(bool set) => set ? b => filter.Matches(b.HoldColor, b.Grade, b.Level, b.Tags, grades) : null;
}
