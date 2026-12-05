// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The editor on a photo that is not a wall (Wall Training): only the tools that shape, colour and name holds. Off by
/// default, so every wall page keeps all its tools.
/// </summary>
public partial class WallPhotoEditor
{
    /// <summary>
    /// Hides what only makes sense on a wall: virtual holds, marking holds changed or unchanged, and the wall border.
    /// </summary>
    [Parameter]
    public bool HoldsOnly { get; set; }

    /// <summary>
    /// Merges and splits through this instead of the wall's service: a host whose holds are not hold rows (Wall
    /// Training's draft). Null, the default, uses the wall's.
    /// </summary>
    [Parameter]
    public IHoldMergeSplitService? MergeSplitOverride { get; set; }

    /// <summary>
    /// Centres and zooms the photo onto this hold once per new value, without selecting or changing it (Wall Training's
    /// "next hold not checked"). Null, the default, does nothing.
    /// </summary>
    [Parameter]
    public Guid? FocusHoldId { get; set; }

    private Guid? focusedHoldId;

    private bool WallHoldToolsAvailable => HoldToolsAvailable && !HoldsOnly;

    private async Task FocusRequestedHoldAsync()
    {
        if (FocusHoldId is not { } id || focusedHoldId == id || Holds.FirstOrDefault(h => h.Id == id) is not { } hold)
        {
            return;
        }

        focusedHoldId = id;
        var zoom = Math.Clamp(0.12 / Math.Max(hold.Radius, 0.004), 2.0, 6.0);
        await JS.InvokeVoidAsync("bwViewport.centerOn", _viewportRef, hold.X, hold.Y, zoom);
    }
}
