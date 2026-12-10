// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Inventory;

/// <summary>Whether a <see cref="WallHoldInventoryRead"/> may be shown.</summary>
public enum WallHoldInventoryStatus
{
    /// <summary>Shown.</summary>
    Shown,

    /// <summary>Nobody signed in, and no share link, tablet or visit for this wall: sign in first.</summary>
    SignIn,

    /// <summary>No such wall, or not one the caller may view (another wall's share link, a wall they are not on).</summary>
    NotFound,

    /// <summary>The wall is in update mode, turned on by somebody else (the wall page's "being updated" notice).</summary>
    BeingUpdated,
}
