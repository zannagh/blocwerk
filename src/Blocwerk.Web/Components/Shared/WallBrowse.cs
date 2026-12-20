// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Which of the browser's two lists somebody opened last, "Gyms" or "Home walls", kept in a cookie by <c>bwPrefs</c>.
/// The menu's entry leads to <see cref="MenuHref"/>, which returns to the list last chosen.
/// </summary>
internal static class WallBrowse
{
    /// <summary>The stored word for the home walls.</summary>
    public const string Home = "home";

    /// <summary>The stored word for the gyms.</summary>
    public const string Gyms = "gyms";

    /// <summary>Where the menu entry leads: the gyms, unless the home walls were chosen last.</summary>
    public const string MenuHref = "/gyms";

    /// <summary>The gyms, chosen on purpose: the page stays on them whatever was chosen before.</summary>
    public const string GymsHref = "/gyms?show=gyms";

    /// <summary>The home walls; the route they always had.</summary>
    public const string HomeWallsHref = "/walls";

    /// <summary>The list chosen last, or null when none was, or before the page is interactive.</summary>
    public static async Task<string?> ReadAsync(IJSRuntime js)
    {
        try
        {
            return await js.InvokeAsync<string?>("bwPrefs.getWallBrowse");
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException or OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Remembers the list; a page that is not interactive yet remembers nothing.</summary>
    public static async Task RememberAsync(IJSRuntime js, string choice)
    {
        try
        {
            await js.InvokeVoidAsync("bwPrefs.setWallBrowse", choice);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException or OperationCanceledException)
        {
            // The choice is a convenience; the lists work without it.
        }
    }
}
