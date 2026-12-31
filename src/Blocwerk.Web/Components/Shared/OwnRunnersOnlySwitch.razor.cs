// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The switch "only my own runners" with the list of what it changes.</summary>
public partial class OwnRunnersOnlySwitch
{
    private bool asking;
    private bool busy;

    /// <summary>Gets or sets the heading.</summary>
    [Parameter]
    public string Title { get; set; } = "Only my own runners";

    /// <summary>Gets or sets a value indicating whether it is on.</summary>
    [Parameter]
    public bool On { get; set; }

    /// <summary>Gets or sets what saves the new value; it returns null or why it was refused.</summary>
    [Parameter]
    [EditorRequired]
    public Func<bool, Task<string?>> Save { get; set; } = null!;

    private bool Off => busy || !RendererInfo.IsInteractive;

    private string? Error { get; set; }

    private async Task SetAsync(bool on)
    {
        if (busy)
        {
            return;
        }

        (busy, Error) = (true, null);
        try
        {
            Error = await Save(on);
            if (Error is null)
            {
                (On, asking) = (on, false);
            }
        }
        finally
        {
            busy = false;
        }
    }
}
