// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The switch "only my own runners". Switching on asks once; switching off asks only when something is waiting, which the
/// server then gets.
/// </summary>
public partial class OwnRunnersOnlySwitch
{
    private const string HoldsLine =
        "A wall that has holds cannot be updated from new photos while this is on. Starting it over works.";

    private OwnRunnersQuestion? asking;
    private bool busy;

    /// <summary>Gets or sets whose photos the lead sentence is about.</summary>
    [Parameter]
    public string Subject { get; set; } = "This wall's photos";

    /// <summary>Gets or sets a value indicating whether it is on.</summary>
    [Parameter]
    public bool On { get; set; }

    /// <summary>Gets or sets what saves the new value; it returns null or why it was refused.</summary>
    [Parameter]
    [EditorRequired]
    public Func<bool, Task<string?>> Save { get; set; } = null!;

    /// <summary>Gets or sets a value indicating whether switching on asks first. A wall being created does not.</summary>
    [Parameter]
    public bool Asks { get; set; } = true;

    /// <summary>Gets or sets what says whether there are holds, asked when switching on.</summary>
    [Parameter]
    public Func<Task<bool>>? HasHolds { get; set; }

    /// <summary>Gets or sets what says whether work is waiting that the server would get, asked when switching off.</summary>
    [Parameter]
    public Func<Task<bool>>? Waiting { get; set; }

    /// <summary>Gets or sets a value indicating whether the switch is held, as while a form is sent.</summary>
    [Parameter]
    public bool Disabled { get; set; }

    private bool Off => busy || Disabled || !RendererInfo.IsInteractive;

    private string? Error { get; set; }

    private async Task ToggleAsync()
    {
        var on = !On;
        if (!Asks)
        {
            await SetAsync(on);
        }
        else if (on)
        {
            asking = new OwnRunnersQuestion(true, HasHolds is not null && await HasHolds() ? HoldsLine : null);
        }
        else if (Waiting is not null && await Waiting())
        {
            asking = new OwnRunnersQuestion(false, "Work is waiting for your machines. Switched off, the server gets it.");
        }
        else
        {
            await SetAsync(false);
        }
    }

    private void Close() => asking = null;

    private async Task SetAsync(bool on)
    {
        if (busy)
        {
            return;
        }

        (busy, Error, asking) = (true, null, null);
        try
        {
            Error = await Save(on);
            if (Error is null)
            {
                On = on;
            }
        }
        finally
        {
            busy = false;
        }
    }
}
