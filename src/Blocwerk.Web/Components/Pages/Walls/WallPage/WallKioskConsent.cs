// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls.WallPage;

/// <summary>
/// The signed-in viewer's own opt-in on this wall's kiosk tablet, as the members list and its dialog show it. Read once
/// with the members list, never while drawing.
/// </summary>
public sealed class WallKioskConsent
{
    public bool Consented { get; set; }

    public bool DialogOpen { get; set; }

    public bool ConfirmRevoke { get; set; }

    public bool Busy { get; set; }

    public bool UsePin { get; set; }

    public string Pin { get; set; } = string.Empty;

    public string? DialogError { get; set; }

    public string? Error { get; set; }

    /// <summary>Opens the dialog. The PIN starts ticked for the privileged: skipping it must be a deliberate untick.</summary>
    public void Open(bool privileged)
    {
        ConfirmRevoke = false;
        Error = null;
        DialogError = null;
        Pin = string.Empty;
        UsePin = privileged;
        DialogOpen = true;
    }

    public void Close()
    {
        DialogOpen = false;
        Pin = string.Empty;
        DialogError = null;
    }

    public void SetUsePin(ChangeEventArgs e)
    {
        UsePin = e.Value is bool value && value;
        DialogError = null;
        if (!UsePin)
        {
            Pin = string.Empty;
        }
    }
}
