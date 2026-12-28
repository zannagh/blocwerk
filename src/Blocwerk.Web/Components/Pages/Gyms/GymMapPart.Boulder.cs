// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// A tap on a dot opens the boulder in the sheet, with the buttons that log it. Dragging the sheet up, or its link, opens the
/// boulder's page; what was logged shows on the map's dots without leaving it.
/// </summary>
public partial class GymMapPart
{
    // The boulder the sheet shows; the section it stands in is open (and in the address) for the way back.
    private GymMapBoulder? tapped;

    /// <summary>Gets or sets what the page does once a climb was logged from the sheet: it reads the dots again.</summary>
    [Parameter]
    public EventCallback OnLogged { get; set; }

    /// <summary>Called by gym-map.js: a dot was tapped.</summary>
    /// <param name="id">The boulder.</param>
    /// <returns>A task that completes when the sheet shows it.</returns>
    [JSInvokable]
    public Task BoulderTapped(Guid id) => InvokeAsync(() =>
    {
        if (OnMap?.FirstOrDefault(b => b.Id == id) is not { } boulder)
        {
            return;
        }

        // The map stays where it is: no section opens (and fits), the sheet shows the boulder.
        (tapped, filtering, stale) = (boulder, false, true);
        StateHasChanged();
    });

    /// <summary>Called by gym-map.js when the sheet is dragged to its top over a boulder: its page opens.</summary>
    /// <returns>A task that completes when the address is written.</returns>
    [JSInvokable]
    public Task OpenTapped() => InvokeAsync(async () =>
    {
        if (tapped is not { } boulder)
        {
            await StayedAsync();
            return;
        }

        try
        {
            await WriteAddressAsync();
            Navigation.NavigateTo(SectionBoulderPage.Href(GymId, boulder.Id));
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException)
        {
            await StayedAsync();
        }
    });

    /// <summary>Called by offline-actions.js once a log has reached the server: the dots show it.</summary>
    /// <returns>A task that completes when the map has the new state.</returns>
    [JSInvokable]
    public async Task OnOfflineQueueFlushed()
    {
        await OnLogged.InvokeAsync();
        await InvokeAsync(StateHasChanged);
    }

    private string BoulderTitle(GymMapBoulder boulder) =>
        string.IsNullOrWhiteSpace(boulder.Name) ? $"A {boulder.HoldColor ?? "boulder"} boulder" : boulder.Name;

    private string BoulderMeta(GymMapBoulder boulder) => string.Join(
        " \u00b7 ",
        new[] { boulder.Grade is { } g ? GradeScale.Display(g, PreferFont) : null, Sections.FirstOrDefault(c => c.Id == boulder.SectionId)?.Name, boulder.SetOn is { } day ? $"Set {SectionPage.Day(day)}" : null }.Where(part => !string.IsNullOrEmpty(part)));

    // The leave did not happen: the script keeps the view again.
    private async Task StayedAsync()
    {
        if (handle is not null)
        {
            await handle.InvokeVoidAsync("stayed");
        }
    }

    internal void CloseBoulder() => (tapped, stale) = (null, true);

    // The map works without it: a log from the sheet then shows on the dots the next time the page is read.
    private async Task RegisterRefreshAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("blocwerkOfflineActions.registerRefresh", self);
        }
        catch (JSException ex)
        {
            Log.LogWarning(ex, "The map of gym {GymId} could not ask to be told about logged climbs", GymId);
        }
    }

    private async Task UnregisterRefreshAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("blocwerkOfflineActions.unregisterRefresh", self);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            // The page is gone with its registry.
        }
    }
}
