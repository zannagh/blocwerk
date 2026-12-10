// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Shared.Ui.Inventory;

/// <summary>The live holds of a <see cref="HoldInventory"/> that have no product yet.</summary>
/// <param name="Count">How many.</param>
/// <param name="Panels">How many on each panel; empty on a wall with fewer than two panels.</param>
public sealed record HoldInventoryUnassigned(int Count, IReadOnlyList<HoldInventoryPanelCount> Panels);
