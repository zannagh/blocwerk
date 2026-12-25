// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Access;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// Where a gym's people draw its map. The drawing lives in the browser (gym-map-builder.js); this page hands it the
/// draft, stores what it sends and gives it the stored draft again. Who may do any of that, the service decides.
/// </summary>
public partial class GymMapBuilder : IAsyncDisposable
{
    private ElementReference root;
    private IJSObjectReference? module;
    private IJSObjectReference? handle;
    private DotNetObjectReference<GymMapBuilder>? self;
    private GymMapDraft? draft;
    private bool loading = true;
    private bool broken;

    /// <summary>Gets or sets the gym of the route.</summary>
    [Parameter]
    public Guid GymId { get; set; }

    [Inject]
    private IGymMapService Maps { get; set; } = null!;

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    [Inject]
    private ILogger<GymMapBuilder> Log { get; set; } = null!;

    /// <summary>Stores the draft; called by gym-map-builder.js. A call that fails in any other way is tried again there.</summary>
    [JSInvokable]
    public async Task<GymMapSaveAnswer> Save(GymMapDocument document, int revision)
    {
        try
        {
            var saved = await Maps.SaveDraftAsync(GymId, document, revision);
            if (!saved.Stored)
            {
                // It may be this very draft, stored by a call whose answer got lost.
                var stored = await Maps.DraftAsync(GymId);
                if (JsonSerializer.Serialize(stored.Document) == JsonSerializer.Serialize(document))
                {
                    return new(true, stored.Revision, null, null, null);
                }
            }

            return new(saved.Stored, saved.Revision, saved.ChangedBy, saved.ChangedAt, null);
        }
        catch (Exception ex) when (ex is UserFacingException or UnauthorizedAccessException or TermsNotAcceptedException or KioskRestrictedException)
        {
            return new(false, revision, null, null, ex.Message);
        }
    }

    /// <summary>The draft as it is stored now; called by gym-map-builder.js when somebody else changed it.</summary>
    [JSInvokable]
    public Task<GymMapDraft> Latest() => Maps.DraftAsync(GymId);

    public async ValueTask DisposeAsync()
    {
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

    protected override async Task OnParametersSetAsync()
    {
        try
        {
            draft = await Maps.DraftAsync(GymId);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            draft = null;
        }

        loading = false;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // The draft comes after the first render when loading it takes a while.
        if (draft is null || broken || self is not null)
        {
            return;
        }

        try
        {
            self = DotNetObjectReference.Create(this);
            module = await JS.InvokeAsync<IJSObjectReference>("import", "/js/gym-map-builder.js");
            handle = await module.InvokeAsync<IJSObjectReference>("mount", root, self, draft);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            Log.LogWarning(ex, "The map builder of gym {GymId} could not be started", GymId);
            broken = true;
            StateHasChanged();
        }
    }
}
