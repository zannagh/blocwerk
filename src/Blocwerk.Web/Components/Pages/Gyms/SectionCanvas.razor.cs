// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The map around a section with dots: a tap either places something or opens a dot.</summary>
public partial class SectionCanvas : IAsyncDisposable
{
    private ElementReference canvas;
    private IJSObjectReference? module;
    private IJSObjectReference? handle;
    private DotNetObjectReference<SectionCanvas>? self;
    private string? sent;
    private bool failed;
    private bool gone;

    /// <summary>Gets or sets the section on its floor.</summary>
    [Parameter]
    [EditorRequired]
    public SectionSpot Spot { get; set; } = null!;

    /// <summary>Gets or sets what the picture is called.</summary>
    [Parameter]
    [EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>Gets or sets the boulders' dots.</summary>
    [Parameter]
    public IReadOnlyList<SectionDot> Dots { get; set; } = [];

    /// <summary>Gets or sets the place of the mark, or null for none.</summary>
    [Parameter]
    public SectionBoulderPlace? Mark { get; set; }

    /// <summary>Gets or sets the mark's colours.</summary>
    [Parameter]
    public string[] MarkFill { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether a tap opens a dot; else it places.</summary>
    [Parameter]
    public bool Opens { get; set; }

    /// <summary>Gets or sets the picture's shape as CSS's aspect-ratio; null keeps a fixed height.</summary>
    [Parameter]
    public string? Ratio { get; set; }

    /// <summary>Gets or sets what is called with a tapped place.</summary>
    [Parameter]
    public EventCallback<SectionBoulderPlace> OnTap { get; set; }

    /// <summary>Gets or sets what is called with a tapped dot's boulder.</summary>
    [Parameter]
    public EventCallback<Guid> OnDot { get; set; }

    /// <summary>Gets or sets what is called when the script did not load.</summary>
    [Parameter]
    public EventCallback OnBroken { get; set; }

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    [Inject]
    private ILogger<SectionCanvas> Log { get; set; } = null!;

    private string Classes => (Ratio is null ? string.Empty : "shaped ") + (Opens ? "opens" : string.Empty);

    /// <summary>Called by gym-map-spot.js: a spot inside the section was tapped.</summary>
    [JSInvokable]
    public Task SpotTapped(double x, double y) => InvokeAsync(() => OnTap.InvokeAsync(new SectionBoulderPlace(x, y)));

    /// <summary>Called by gym-map-spot.js: a dot was tapped.</summary>
    [JSInvokable]
    public Task DotTapped(Guid id) => InvokeAsync(() => OnDot.InvokeAsync(id));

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
                // The dots go only when they changed.
                var dots = JsonSerializer.Serialize(Dots);
                var changed = dots != sent;
                sent = dots;
                await handle.InvokeVoidAsync("show", MarkFill, Mark is null ? null : new[] { Mark.X, Mark.Y }, changed ? Dots : null);
            }
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            Log.LogWarning(ex, "The map of a section could not be drawn");
            if (handle is null && !failed)
            {
                failed = true;
                await OnBroken.InvokeAsync();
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

    private static double[][] Points(IReadOnlyList<GymMapPoint> points) => [.. points.Select(p => new[] { p.X, p.Y })];

    // The floor as gym-map-draw.js draws it. The chosen section stays without its name: the dots go there.
    private object Drawing() => new
    {
        Spot.SectionId,
        Opens,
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
