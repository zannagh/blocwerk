// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// Which floor shows and which section is open. Both stand in the address, changed without a navigation, so that Back from a
/// boulder comes back to them; the page that shows stands there too, which the carousel writes itself.
/// </summary>
public partial class GymMapPart : IAsyncDisposable
{
    private ElementReference root;
    private IJSObjectReference? module;
    private IJSObjectReference? handle;
    private DotNetObjectReference<GymMapPart>? self;
    private GymMapFloor floor = null!;
    private GymSectionCard? open;
    private int logged;

    // The script did not load: the page with the list comes up by itself.
    private bool broken;

    // The script and the address are behind what is shown.
    private bool stale;

    /// <summary>Gets or sets the gym.</summary>
    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets its published map, with at least one floor that has something drawn; null for a gym without one.</summary>
    [Parameter]
    [EditorRequired]
    public GymMapDocument? Map { get; set; }

    /// <summary>Gets or sets its open sections.</summary>
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<GymSectionCard> Sections { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether grades are shown on the Font scale.</summary>
    [Parameter]
    public bool PreferFont { get; set; }

    /// <summary>Gets or sets a value indicating whether the reader sees the gym's levels, else grades on their scale.</summary>
    [Parameter]
    public bool SeesLevels { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether climbs can be logged here by grade.</summary>
    [Parameter]
    public bool Loggable { get; set; }

    /// <summary>Gets or sets who the gym is, above the map.</summary>
    [Parameter]
    public RenderFragment? Header { get; set; }

    /// <summary>Gets or sets the page about the gym itself.</summary>
    [Parameter]
    public RenderFragment? Info { get; set; }

    /// <summary>Gets or sets what stands above the sections: logging by grade.</summary>
    [Parameter]
    public RenderFragment? Log { get; set; }

    /// <summary>Gets or sets what stands below the sections, for the gym's team.</summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private ILogger<GymMapPart> Logger { get; set; } = null!;

    [Inject]
    private IGymPreferenceService Preferences { get; set; } = null!;

    /// <summary>Gets or sets the gym as it was on the day of a past session open for logging; null for the gym as it is now.</summary>
    [Parameter]
    public PastGymView? Past { get; set; }

    /// <summary>Gets or sets what stands above every page, such as a session that is open here.</summary>
    [Parameter]
    public RenderFragment? Notice { get; set; }

    // The day the ages count from: the past session's, else today.
    private DateOnly Today => Past?.Day ?? DateOnly.FromDateTime(DateTime.UtcNow);

    private GymMapDocument Plan => Map ?? NoMap;

    private bool HasMap => Map is not null;

    // What the card over the map shows; null while there is none.
    private string? Card => filtering ? "filter" : tapped is not null ? "boulder" : open is not null && !fromList ? "section" : null;

    /// <summary>Called by gym-map.js: a section was tapped on the canvas, or the floor beside them.</summary>
    [JSInvokable]
    public Task SectionTapped(Guid? id) => InvokeAsync(() =>
    {
        if (id is null)
        {
            Close();
        }
        else if (Sections.FirstOrDefault(c => c.Id == id) is { } card)
        {
            Open(card);
        }

        StateHasChanged();
    });

    public async ValueTask DisposeAsync()
    {
        await UnregisterRefreshAsync();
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

    /// <summary>Whether there is anything to draw of a floor.</summary>
    internal static bool IsDrawn(GymMapFloor floor) => floor.Outline is not null || floor.Sections.Any(s => s.Points is not null);

    internal void ShowFloor(GymMapFloor shown)
    {
        if (shown.Id != floor.Id)
        {
            (floor, open, tapped, stale) = (shown, null, null, true);
        }
    }

    internal void Open(GymSectionCard card) => (floor, open, tapped, filtering, fromList, stale) = (FloorOf(card.Id) ?? floor, card, null, false, false, true);

    internal void Close() => (open, tapped, fromList, stale) = (null, null, false, true);

    internal async Task WriteAddressAsync()
    {
        await using var address = await JS.InvokeAsync<IJSObjectReference>("import", "/js/page-address.js");
        if (address is not null)
        {
            var path = Navigation.ToAbsoluteUri(Navigation.Uri).AbsolutePath;
            // First what the way back needs most: who goes on at once leaves the rest unwritten, and a section names its floor.
            await address.InvokeVoidAsync("setQuery", path, "section", open?.Id.ToString());
            await address.InvokeVoidAsync("setQuery", path, "floor", floor.Id == Plan.Floors[0].Id ? null : floor.Id.ToString());
            await address.InvokeVoidAsync("setQuery", path, "color", filter.Colors.Count > 0 ? string.Join(',', filter.Colors) : null);
            await address.InvokeVoidAsync("setQuery", path, "from", filter.From);
            await address.InvokeVoidAsync("setQuery", path, "to", filter.To);
            await address.InvokeVoidAsync("setQuery", path, "like", filter.Like?.Slug);
        }
    }

    // Read once: the address is changed behind the router's back afterwards.
    protected override async Task OnInitializedAsync()
    {
        var query = QueryHelpers.ParseQuery(Navigation.ToAbsoluteUri(Navigation.Uri).Query);
        string? Asked(string name) => query.TryGetValue(name, out var value) ? value.ToString() : null;
        Guid? Named(string name) => Guid.TryParse(Asked(name), out var id) ? id : null;
        // The floor and the view first: the page may render while the remembered filter is read.
        floor = Plan.Floors.FirstOrDefault(f => f.Id == Named("floor")) ?? Plan.Floors.FirstOrDefault(IsDrawn) ?? Plan.Floors[0];
        var list = query.TryGetValue("view", out var view) && view == "list";
        first = view == "info" ? 0 : list && HasMap ? 2 : 1;

        // An address that names a filter wins; else what this person last used in this gym. What of it does not hang today
        // stays kept for the day it does.
        var asked = new[] { "color", "from", "to", "like" }.Any(name => Asked(name) is not null);
        var kept = asked ? null : await RememberedAsync();
        ReadFilter(kept is null ? Asked : Remembered(kept));

        if (Sections.FirstOrDefault(c => c.Id == Named("section")) is { } card)
        {
            Open(card);
            fromList = swapped = list || !HasMap;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            if (firstRender)
            {
                self = DotNetObjectReference.Create(this);
                if (HasMap)
                {
                    module = await JS.InvokeAsync<IJSObjectReference>("import", "/js/gym-map.js");
                    handle = await module.InvokeAsync<IJSObjectReference>("mount", root, self);
                }

                stale = true;
                await RegisterRefreshAsync();
            }

            if (swapped != InList)
            {
                swapped = InList;
                await SwapListAsync();
            }

            if (stale)
            {
                stale = false;
                await SyncAsync();
            }
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            Logger.LogWarning(ex, "The map of gym {GymId} could not be drawn", GymId);
            if (handle is null && !broken)
            {
                broken = true;
                await ShowListAsync();
                StateHasChanged();
            }
        }
    }

    private static string Pressed(bool on) => on ? "true" : "false";

    private GymMapFloor? FloorOf(Guid section) => Plan.Floors.FirstOrDefault(f => f.Sections.Any(s => s.Id == section));

    private async Task SyncAsync()
    {
        if (handle is not null)
        {
            await handle.InvokeVoidAsync("show", Drawing(), fromList ? null : open?.Id);
        }

        await WriteAddressAsync();
    }
}
