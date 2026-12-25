// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// Where a gym's people draw its map. The drawing lives in the browser (gym-map-builder.js); this page hands it the
/// draft and takes its calls (<see cref="GymMapBuilderCalls"/>). Who may do any of that, the service decides.
/// </summary>
public partial class GymMapBuilder : IAsyncDisposable
{
    private ElementReference root;
    private IJSObjectReference? module;
    private IJSObjectReference? handle;
    private DotNetObjectReference<GymMapBuilderCalls>? self;
    private GymMapDraft? draft;
    private bool loading = true;
    private bool broken;

    // The gym the draft and the script are of.
    private Guid loadedGym;

    // Counts the scripts taken down: a mount that answers late is for one of those.
    private int closed;

    /// <summary>Gets or sets the gym of the route.</summary>
    [Parameter]
    public Guid GymId { get; set; }

    [Inject]
    private IGymMapService Maps { get; set; } = null!;

    [Inject]
    private IGymPlanPictureService Pictures { get; set; } = null!;

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    [Inject]
    private ILogger<GymMapBuilder> Log { get; set; } = null!;

    /// <summary>Gets what the script of the gym shown calls.</summary>
    internal GymMapBuilderCalls Calls { get; private set; } = null!;

    public async ValueTask DisposeAsync()
    {
        await CloseScriptAsync();
        GC.SuppressFinalize(this);
    }

    protected override async Task OnParametersSetAsync()
    {
        var gym = GymId;
        if (gym != loadedGym && !loading)
        {
            // Another gym in the same page: the first one's drawing goes with its script.
            // Set first: of two quick jumps the later one stays.
            (draft, loading, broken, loadedGym) = (null, true, false, gym);
            await CloseScriptAsync();
            if (gym != loadedGym)
            {
                return;
            }
        }

        loadedGym = gym;
        Calls = new GymMapBuilderCalls(gym, Maps, Pictures);
        GymMapDraft? found;
        try
        {
            found = await Maps.DraftAsync(gym);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            found = null;
        }

        if (gym == loadedGym)
        {
            (draft, loading) = (found, false);
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // The draft comes after the first render when loading it takes a while.
        if (draft is null || broken || self is not null)
        {
            return;
        }

        var turn = closed;
        try
        {
            var mine = self = DotNetObjectReference.Create(Calls);
            var loaded = await Calls.LoadedAsync(draft);
            var imported = await JS.InvokeAsync<IJSObjectReference>("import", "/js/gym-map-builder.js");
            if (turn != closed)
            {
                await imported.DisposeAsync();
                return;
            }

            module = imported;
            var mounted = await imported.InvokeAsync<IJSObjectReference>("mount", root, mine, loaded);
            if (turn != closed)
            {
                // Left while it was mounting: nobody else knows of it to take it down.
                await mounted.InvokeVoidAsync("dispose");
                await mounted.DisposeAsync();
                return;
            }

            handle = mounted;
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            Log.LogWarning(ex, "The map builder of gym {GymId} could not be started", loadedGym);
            broken = true;
            StateHasChanged();
        }
    }

    private async Task CloseScriptAsync()
    {
        closed++;
        var (script, loaded, reference) = (handle, module, self);
        (handle, module, self) = (null, null, null);
        try
        {
            if (script is not null)
            {
                await script.InvokeVoidAsync("dispose");
                await script.DisposeAsync();
            }

            if (loaded is not null)
            {
                await loaded.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
            // Circuit already gone; the browser dropped the listeners with the page.
        }

        reference?.Dispose();
    }
}
