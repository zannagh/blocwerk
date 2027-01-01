// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Shared.Ui.Inventory;

/// <summary>
/// A wall's hold inventory: its live holds grouped by the shared product they are, read from the holds document (and
/// the wall document's panels). The same for the Server page and the offline client's, and the same for every viewer:
/// the document lists a product that isn't approved by its name only, with no picture and no link.
/// </summary>
/// <remarks>
/// A hold kept unconfirmed from an earlier generation (<see cref="HoldsDocumentHold.Kept"/>) is left out, as the wall
/// view leaves it out of its hold count. The source is the built wall only; a planned wall's inventory (filled in
/// before its holds are on a photo) would be a second source of the same groups.
/// </remarks>
public sealed class HoldInventory
{
    private HoldInventory(IReadOnlyList<HoldInventoryGroup> groups, HoldInventoryUnassigned? unassigned, int holdCount)
    {
        Groups = groups;
        Unassigned = unassigned;
        HoldCount = holdCount;
        Manufacturers = groups.Select(g => g.Product.Manufacturer)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Gets the products, most holds first (then by manufacturer and name).</summary>
    public IReadOnlyList<HoldInventoryGroup> Groups { get; }

    /// <summary>Gets the holds without a product, or null when every hold has one.</summary>
    public HoldInventoryUnassigned? Unassigned { get; }

    /// <summary>Gets the number of live holds, with and without a product.</summary>
    public int HoldCount { get; }

    /// <summary>Gets the manufacturers of the listed products, by name.</summary>
    public IReadOnlyList<string> Manufacturers { get; }

    /// <summary>Gets the number of products.</summary>
    public int ProductCount => Groups.Count;

    /// <summary>Gets a value indicating whether the wall has no live holds at all.</summary>
    public bool IsEmpty => HoldCount == 0;

    /// <summary>Groups a wall's live holds by product.</summary>
    /// <param name="holds">The holds document, or null when there is none.</param>
    /// <param name="panels">The wall's live panels; with fewer than two, no group says where its holds are.</param>
    /// <returns>The inventory.</returns>
    public static HoldInventory From(HoldsDocument? holds, IReadOnlyList<WallDocumentPanel>? panels)
    {
        var live = holds?.Holds.Where(h => !h.Kept).ToList() ?? [];
        var products = (holds?.Products ?? []).ToDictionary(p => p.Id);
        var where = HoldInventoryPanels.Namer(panels);

        var groups = live
            .Where(h => h.Product is { } id && products.ContainsKey(id))
            .GroupBy(h => h.Product!.Value)
            .Select(g => new HoldInventoryGroup(
                products[g.Key],
                g.Count(),
                HoldInventoryPanels.Count(g, where),
                g.Where(h => h.SetMember is not null).Select(h => h.SetMember!.Value).ToHashSet(),
                g.Count(h => h.SetMember is null)))
            .OrderByDescending(g => g.Count)
            .ThenBy(g => g.Product.Manufacturer, StringComparer.OrdinalIgnoreCase)
            .ThenBy(g => g.Product.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // A hold naming a product the document does not list (it never should) counts as one without a product.
        var without = live.Where(h => h.Product is not { } id || !products.ContainsKey(id)).ToList();
        var unassigned = without.Count == 0
            ? null
            : new HoldInventoryUnassigned(without.Count, HoldInventoryPanels.Count(without, where));
        return new HoldInventory(groups, unassigned, live.Count);
    }

    /// <summary>The groups to show: one manufacturer's or all, in the chosen order.</summary>
    /// <param name="manufacturer">A manufacturer's name, or null or empty for all.</param>
    /// <param name="sort">The order.</param>
    /// <returns>The groups.</returns>
    public IReadOnlyList<HoldInventoryGroup> Shown(string? manufacturer, HoldInventorySort sort)
    {
        var shown = string.IsNullOrEmpty(manufacturer)
            ? Groups
            : Groups.Where(g => string.Equals(g.Product.Manufacturer, manufacturer, StringComparison.OrdinalIgnoreCase));
        return sort switch
        {
            HoldInventorySort.FewestFirst => shown
                .OrderBy(g => g.Count)
                .ThenBy(g => g.Product.Manufacturer, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.Product.Name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            HoldInventorySort.Name => shown
                .OrderBy(g => g.Product.Manufacturer, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.Product.Name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            _ => shown.ToList(),
        };
    }
}
