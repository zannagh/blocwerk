// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Holds;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The floor around a boulder's section with a dot where it stands. It keeps no place itself: the form does.</summary>
public partial class SectionBoulderSpot : IAsyncDisposable
{
    private ElementReference canvas;
    private IJSObjectReference? module;
    private IJSObjectReference? handle;
    private DotNetObjectReference<SectionBoulderSpot>? self;

    // The script did not load: the form works on without the map.
    private bool broken;
    private bool gone;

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

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    [Inject]
    private ILogger<SectionBoulderSpot> Log { get; set; } = null!;

    /// <summary>Called by gym-map-spot.js: a spot inside the section was tapped.</summary>
    [JSInvokable]
    public Task SpotTapped(double x, double y) => InvokeAsync(() =>
        Busy ? Task.CompletedTask : PlaceChanged.InvokeAsync(new SectionBoulderPlace(x, y)));

    public async ValueTask DisposeAsync()
    {
        gone = true;
        try
        {
            if (handle is not null)
            {
                await handle.InvokeVoidAsync("dispose");
                await handle.DisposeAsync();
            }

            if (module is not null)
            {
                await module.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
            // Circuit already gone; the browser dropped the listeners with the page.
        }

        self?.Dispose();
        GC.SuppressFinalize(this);
    }

    internal Task TakeOffAsync() => PlaceChanged.InvokeAsync(null);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            if (firstRender)
            {
                await MountAsync();
            }

            if (handle is not null)
            {
                await handle.InvokeVoidAsync("show", Fills(Color), Place is null ? null : new[] { Place.X, Place.Y });
            }
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            Log.LogWarning(ex, "The map for a boulder's place could not be drawn");
            if (handle is null && !broken)
            {
                broken = true;
                StateHasChanged();
            }
        }
    }

    // The page may be left while this waits: nothing is mounted on a gone one, and what was mounted is taken down.
    private async Task MountAsync()
    {
        self = DotNetObjectReference.Create(this);
        var imported = await JS.InvokeAsync<IJSObjectReference>("import", "/js/gym-map-spot.js");
        if (gone)
        {
            await imported.DisposeAsync();
            return;
        }

        module = imported;
        var mounted = await imported.InvokeAsync<IJSObjectReference>("mount", canvas, self, Drawing());
        if (gone)
        {
            await mounted.InvokeVoidAsync("dispose");
            await mounted.DisposeAsync();
            return;
        }

        handle = mounted;
    }

    // What the dot is filled with: grey while no colour is picked, four quarters for "several" as .hold-dot-several has them.
    private static string[] Fills(string? key) => key switch
    {
        null => ["#9a9a9a"],
        SectionColors.Several => ["#cc3333", "#e6c800", "#33aa44", "#3366dd"],
        _ => [HoldPalette.Hex(key)],
    };

    private static double[][] Points(IReadOnlyList<GymMapPoint> points) => [.. points.Select(p => new[] { p.X, p.Y })];

    // The floor as gym-map-draw.js draws it. The chosen section stays without its name: the dot goes there.
    private object Drawing() => new
    {
        Spot.SectionId,
        Spot.Floor.Width,
        Spot.Floor.Height,
        Outline = Spot.Floor.Outline is { } outline ? Points(outline) : null,
        Walls = Spot.Floor.Walls.Select(w => Points(w.Points)),
        Labels = Spot.Floor.Labels.Select(l => new { l.Text, At = new[] { l.X, l.Y } }),
        Sections = Spot.Floor.Sections.Where(s => s.Points is not null).Select(s => new
        {
            s.Id,
            Name = s.Id == Spot.SectionId ? string.Empty : s.Name ?? string.Empty,
            Points = Points(s.Points!),
            Lines = Array.Empty<string[]>(),
        }),
    };
}
