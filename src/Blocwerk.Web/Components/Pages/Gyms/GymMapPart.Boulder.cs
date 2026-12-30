// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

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

        // Its section is framed by the script and does not open: closing the card shows the whole floor again.
        (tapped, filtering, stale) = (boulder, false, true);
        StateHasChanged();
    });

    /// <summary>Called by gym-map.js: a boulder was tapped in a section's card, which then shows the boulder.</summary>
    /// <param name="id">The boulder.</param>
    /// <returns>A task that completes when the card shows it, or its page is on the way.</returns>
    [JSInvokable]
    public Task RowTapped(Guid id)
    {
        // One of a past day is not among today's: its page has it.
        if (OnMap?.Any(b => b.Id == id) == true)
        {
            return BoulderTapped(id);
        }

        return InvokeAsync(() => Navigation.NavigateTo(SectionBoulderPage.Href(GymId, id)));
    }

    /// <summary>Called by gym-map.js: the card was dragged down, or the whole floor is asked for.</summary>
    /// <param name="all">Whether nothing stays open: a boulder's card otherwise gives way to its section's.</param>
    /// <returns>A task that completes when the card is closed.</returns>
    [JSInvokable]
    public Task CardClosed(bool all) => InvokeAsync(() =>
    {
        if (all)
        {
            CloseCards();
        }
        else
        {
            CloseCard();
        }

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
        logged++;
        await OnLogged.InvokeAsync();
        await InvokeAsync(StateHasChanged);
    }

    // The leave did not happen: the script keeps the view again.
    private async Task StayedAsync()
    {
        if (handle is not null)
        {
            await handle.InvokeVoidAsync("stayed");
        }
    }

    internal void CloseBoulder() => (tapped, stale) = (null, true);

    // What the card shows goes: the filter, else the boulder, else the section.
    internal void CloseCard()
    {
        if (filtering)
        {
            ToggleFiltering();
        }
        else if (tapped is not null)
        {
            CloseBoulder();
        }
        else
        {
            Close();
        }
    }

    // Nothing stays open over the map.
    private void CloseCards()
    {
        while (Card is not null)
        {
            CloseCard();
        }
    }

    // The map works without it: a log from the sheet then shows on the dots the next time the page is read.
    private async Task RegisterRefreshAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("blocwerkOfflineActions.registerRefresh", self);
        }
        catch (JSException ex)
        {
            Logger.LogWarning(ex, "The map of gym {GymId} could not ask to be told about logged climbs", GymId);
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
