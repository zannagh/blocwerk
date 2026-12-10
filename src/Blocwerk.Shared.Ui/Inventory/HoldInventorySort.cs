// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Shared.Ui.Inventory;

/// <summary>The order of a <see cref="HoldInventory"/>'s products.</summary>
public enum HoldInventorySort
{
    /// <summary>Most holds first.</summary>
    MostFirst,

    /// <summary>Fewest holds first.</summary>
    FewestFirst,

    /// <summary>By manufacturer, then product name.</summary>
    Name,
}
