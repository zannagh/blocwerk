// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;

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

    private bool WallHoldToolsAvailable => HoldToolsAvailable && !HoldsOnly;
}
