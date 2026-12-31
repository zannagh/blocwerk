// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>What the wall editor shows on the photo, and keeping that in the member's cookie.</summary>
public partial class WallPhotoEditor
{
    /// <summary>
    /// Copies a stored overlay preference onto the fields the overlay renders from, and records it
    /// as the value already in the cookie so restoring it never writes the cookie straight back.
    /// </summary>
    private void ApplyViewPreference(WallViewPreference preference)
    {
        _showNames = preference.ShowNames;
        _showBorder = preference.ShowBorder;
        _showChanges = preference.ShowChanges;
        _incompleteCriteria = preference.IncompleteCriteria;
        _showSuggested = preference.ShowSuggested;
        sharpPicture = preference.SharpPicture;

        // Straight to the tool state rather than through SetMode: SetMode also clears the previous
        // tool's transient state and writes the preference back, neither of which means anything
        // while we are still restoring it. WallViewPreference only ever hands back a tool it
        // considers safe to reopen in — a destructive or contextual tool falls through and
        // leaves the editor in its own default.
        if (WallViewPreference.IsRestorable(preference.Tool))
        {
            tools.SetTool(preference.Tool);
        }

        _savedViewPreference = preference;
    }

    /// <summary>The overlay state as it would be stored.</summary>
    private WallViewPreference CurrentViewPreference =>
        new(_showNames, _showBorder, _showChanges, _incompleteCriteria, _mode, _showSuggested, sharpPicture);

    /// <summary>
    /// Writes the overlay toggles back to their cookie, but only when they actually moved — every
    /// toggle and the whole shortcut path funnel through here, so an unrelated key press costs no
    /// interop round-trip. <see cref="_savedViewPreference"/> is advanced only once the write has
    /// gone through, so a failed interop call is retried on the next change rather than swallowed.
    /// </summary>
    private async Task SaveViewPreferenceAsync()
    {
        var current = CurrentViewPreference;
        if (current == _savedViewPreference || !RendererInfo.IsInteractive)
        {
            return;
        }

        try
        {
            await JS.InvokeVoidAsync("bwPrefs.setWallView", current.ToCookieValue());
            _savedViewPreference = current;
        }
        catch (Exception)
        {
            /* interop unavailable — the toggle still works for this session, it just isn't stored. */
        }
    }

    private async Task ToggleShowNames()
    {
        _showNames = !_showNames;
        await SaveViewPreferenceAsync();
    }

    private async Task ToggleShowBorder()
    {
        _showBorder = !_showBorder;
        await SaveViewPreferenceAsync();
    }

    private async Task ToggleShowChanges()
    {
        _showChanges = !_showChanges;
        await SaveViewPreferenceAsync();
    }

    private async Task ToggleShowSuggested()
    {
        _showSuggested = !_showSuggested;
        await SaveViewPreferenceAsync();
    }

    private async Task ToggleIncompleteCriteria()
    {
        CycleIncompleteCriteria();
        await SaveViewPreferenceAsync();
    }
}
