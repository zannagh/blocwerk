// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Shared.Ui.Inventory;

/// <summary>One product of a <see cref="HoldInventory"/>: how many of the wall's live holds are it, and where.</summary>
/// <param name="Product">The product, as the holds document lists it (no picture or link unless approved).</param>
/// <param name="Count">How many live holds are it.</param>
/// <param name="Panels">How many on each panel; empty on a wall with fewer than two panels.</param>
/// <param name="Present">The holds of the set that are on the wall.</param>
public sealed record HoldInventoryGroup(HoldsDocumentProduct Product, int Count, IReadOnlyList<HoldInventoryPanelCount> Panels, IReadOnlySet<Guid>? Present = null)
{
    /// <summary>The names of the set's holds that are not on the wall; empty for a product that is no set.</summary>
    public IReadOnlyList<string> Missing =>
        [.. (Product.Set ?? []).Where(m => Present?.Contains(m.Id) != true).Select(m => m.Name)];
}
