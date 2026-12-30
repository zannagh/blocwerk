// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Shared;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The page with the list of sections. On a phone, and in a gym without a map, a section and the filter open in the list
/// itself. In a wide window the list stands beside the map, and both open in the map's card, which takes the list's place.
/// </summary>
public partial class GymMapPart
{
    // A gym without a map: one floor with nothing on it, so every section stands on none.
    internal static readonly GymMapDocument NoMap = new([new GymMapFloor(Guid.Empty, string.Empty, 1, 1, null, [], [], [])]);

    // The pages that share the column beside the map.
    private static readonly int[] Column = [2, 0];

    private WallCarousel? pages;

    // The page the address asks for.
    private int first = 1;

    // The open section stands in the list, not in the map's card.
    private bool fromList;

    // The filter's pickers stand in the list.
    private bool filtersList;

    // Whether the browser was told that a section stands in the list.
    private bool swapped;

    // The section last opened there: the way back leads to its card.
    private Guid? cameFrom;

    private bool InList => fromList && open is not null;

    internal async Task OpenFromListAsync(GymSectionCard card)
    {
        var beside = await IsBesideAsync();
        if (!beside)
        {
            await KeepListAsync();
        }

        Open(card);
        (fromList, filtersList, cameFrom) = (!beside, false, card.Id);
    }

    internal async Task FilterListAsync()
    {
        if (!filtersList && await IsBesideAsync())
        {
            ToggleFiltering();
        }
        else
        {
            filtersList = !filtersList;
        }
    }

    internal async Task ShowOnMapAsync()
    {
        (fromList, stale) = (false, true);
        if (pages is not null)
        {
            await pages.GoToPageAsync(1);
        }
    }

    // Side by side the card stands over Info and Sections: who asks for one of them is done with the card.
    private async Task PagePressedAsync(int page)
    {
        if (Card is not null && await IsBesideAsync())
        {
            CloseCards();
        }
    }

    private async Task ShowListAsync()
    {
        if (pages is not null && HasMap)
        {
            fromList = open is not null;
            await pages.GoToPageAsync(2, smooth: false);
        }
    }

    // Whether the pages stand side by side: only the browser knows.
    private async Task<bool> IsBesideAsync()
    {
        try
        {
            return handle is not null && await handle.InvokeAsync<bool>("beside");
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            Logger.LogDebug(ex, "The map of gym {GymId} did not say how it stands", GymId);
            return false;
        }
    }

    // Before a section takes the list's place. It opens also where this fails.
    private async Task KeepListAsync()
    {
        try
        {
            await ListScriptAsync("keep", root);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            Logger.LogDebug(ex, "The list of gym {GymId} did not keep its place", GymId);
        }
    }

    // A section that opens in the list starts at its top; the way back finds the list where it was.
    private Task SwapListAsync() => ListScriptAsync("swap", root, InList, cameFrom);

    private async Task ListScriptAsync(string what, params object?[] with)
    {
        await using var script = await JS.InvokeAsync<IJSObjectReference>("import", "/js/gym-list.js");
        if (script is not null)
        {
            await script.InvokeVoidAsync(what, with);
        }
    }
}
