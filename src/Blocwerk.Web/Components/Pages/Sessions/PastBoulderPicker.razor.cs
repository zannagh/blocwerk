// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Helpers;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>Ticks boulders for a past session. The map is read once; the boulders again when the day changes.</summary>
public partial class PastBoulderPicker
{
    private static readonly AttemptType[] Results = [AttemptType.Flash, AttemptType.Send, AttemptType.Attempt];

    private DateOnly? read;
    private GymDay? found;
    private bool failed;
    private Task<GymMapDocument?>? map;
    private GymMapDocument? drawn;
    private bool broken;
    private Guid? open;
    private GymDayBoulder? asked;

    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    [Parameter]
    [EditorRequired]
    public DateOnly Day { get; set; }

    [Parameter]
    public bool PreferFont { get; set; } = true;

    /// <summary>Gets or sets the picks, which the page keeps and saves.</summary>
    [Parameter]
    [EditorRequired]
    public PastPicks Picks { get; set; } = null!;

    [Parameter]
    public EventCallback OnChanged { get; set; }

    [Inject]
    private ISectionBoulderService Boulders { get; set; } = null!;

    [Inject]
    private IGymMapService Maps { get; set; } = null!;

    [Inject]
    private ILogger<PastBoulderPicker> Log { get; set; } = null!;

    internal static string Words(int count) => count == 1 ? "1 boulder" : $"{count} boulders";

    protected override async Task OnParametersSetAsync()
    {
        var day = Day;
        if (read == day)
        {
            return;
        }

        read = day;
        (found, failed, asked) = (null, false, null);
        map ??= ReadMapAsync();
        try
        {
            var there = await Boulders.OnDayAsync(GymId, day);
            drawn = await map;
            if (read != day)
            {
                return; // another day was picked meanwhile
            }

            found = there;
            Picks.KeepOnly(there);
        }
        catch (Exception ex)
        {
            Log.LogWarning(ex, "Could not read the boulders of gym {GymId}", GymId);
            if (read != day)
            {
                return;
            }

            failed = true;
            Picks.Clear();
        }

        await OnChanged.InvokeAsync();
    }

    // The picture is an extra: without it the list still ticks.
    private async Task<GymMapDocument?> ReadMapAsync()
    {
        try
        {
            return await Maps.PublishedAsync(GymId);
        }
        catch (Exception ex)
        {
            Log.LogWarning(ex, "Could not read the map of gym {GymId}", GymId);
            return null;
        }
    }

    private SectionSpot? Spot(Guid section) =>
        drawn?.Floors.FirstOrDefault(f => f.Sections.Any(s => s.Id == section && s.Points is not null)) is { } floor
            ? new SectionSpot(floor, section)
            : null;

    // A dot shows this day's result only, picked or logged before.
    private List<SectionDot> Dots(GymDaySection section, SectionSpot spot) =>
    [
        .. section.Boulders.Where(b => b.Place is { } at && GymMapShape.Contains(spot.Shape, at.X, at.Y)).Select(b => new SectionDot(
            b.Id,
            [b.Place!.X, b.Place.Y],
            SectionDot.Fills(b.HoldColor),
            b.Grade is { } grade ? GradeScale.Display(grade, PreferFont) : null,
            SectionDot.ChecksOf(Picks.Of(b.Id) ?? b.Logged))),
    ];

    private string Meta(GymDayBoulder boulder) => string.Join(" · ", new[]
    {
        boulder.Grade is { Length: > 0 } grade ? GradeScale.Display(grade, PreferFont) : null,
        boulder.IsGone ? "gone" : null,
    }.Where(t => t is not null));

    private string? Result(GymDayBoulder boulder) =>
        Picks.Of(boulder.Id) is { } picked ? $"Picked: {picked}"
        : boulder.Logged is { } logged ? $"Logged that day: {logged}"
        : null;

    private void Toggle(Guid section) => open = open == section ? null : section;

    private void Ask(GymDayBoulder? boulder) => asked = boulder is null || PastPicks.IsDone(boulder) ? null : boulder;

    private Task ChooseAsync(GymDayBoulder boulder, AttemptType? type)
    {
        if (type is { } result)
        {
            Picks.Set(boulder, result);
        }
        else
        {
            Picks.Remove(boulder.Id);
        }

        asked = null;
        return OnChanged.InvokeAsync();
    }
}
