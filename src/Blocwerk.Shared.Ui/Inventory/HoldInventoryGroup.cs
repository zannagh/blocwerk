// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Shared.Ui.Inventory;

/// <summary>One product of a <see cref="HoldInventory"/>: how many of the wall's live holds are it, and where.</summary>
/// <param name="Product">The product, as the holds document lists it (no picture or link unless approved).</param>
/// <param name="Count">How many live holds are it.</param>
/// <param name="Panels">How many on each panel; empty on a wall with fewer than two panels.</param>
/// <param name="Present">The holds of the set that are on the wall, as far as the holds say which one they are.</param>
/// <param name="Unrecorded">How many of the product's holds do not say which one of the set they are.</param>
public sealed record HoldInventoryGroup(HoldsDocumentProduct Product, int Count, IReadOnlyList<HoldInventoryPanelCount> Panels, IReadOnlySet<Guid>? Present = null, int Unrecorded = 0)
{
    /// <summary>How many of the set's holds are known to be on the wall.</summary>
    public int Recorded => (Product.Set ?? []).Count(m => Present?.Contains(m.Id) == true);

    /// <summary>
    /// The names of the set's holds that are not on the wall; empty for a product that is no set, and while any of its
    /// holds does not say which one it is, as that one could be any of them.
    /// </summary>
    public IReadOnlyList<string> Missing => Unrecorded > 0
        ? []
        : [.. (Product.Set ?? []).Where(m => Present?.Contains(m.Id) != true).Select(m => m.Name)];
}
