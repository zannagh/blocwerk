// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Core.Services.Inventory;

/// <summary>What <see cref="IWallHoldInventoryReader"/> read.</summary>
/// <param name="Status">Whether the inventory is shown, and why not.</param>
/// <param name="WallName">The wall's name, when shown.</param>
/// <param name="CanEditHolds">True for a wall owner, admin or moderator on the wall's own route (not a share link).</param>
/// <param name="Holds">The holds document, when shown.</param>
/// <param name="Panels">The wall document's live panels, when shown.</param>
public sealed record WallHoldInventoryRead(
    WallHoldInventoryStatus Status,
    string? WallName = null,
    bool CanEditHolds = false,
    HoldsDocument? Holds = null,
    IReadOnlyList<WallDocumentPanel>? Panels = null)
{
    public static WallHoldInventoryRead Refused(WallHoldInventoryStatus status) => new(status);
}
