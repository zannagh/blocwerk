// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Shared.Ui.Inventory;

namespace Blocwerk.Core.Tests;

/// <summary>A wall's hold inventory, grouped from the holds document: counts, panels, order, filter and totals.</summary>
public sealed class HoldInventoryTests
{
    private static readonly HoldsDocumentProduct Jug = new(Guid.NewGuid(), "Euro Holds", "Jug", "https://example.com/jug", "ab12");
    private static readonly HoldsDocumentProduct Crimp = new(Guid.NewGuid(), "Euro Holds", "Crimp", null, null);
    private static readonly HoldsDocumentProduct Pinch = new(Guid.NewGuid(), "Kilter", "Pinch", null, null);
    private static readonly WallDocumentPanel Centre = new(Guid.NewGuid(), 0, 0, 0, null, "image/jpeg");
    private static readonly WallDocumentPanel Right = new(Guid.NewGuid(), 1, 0, 0, null, "image/jpeg");

    [Fact]
    public void Holds_AreGroupedByProduct_MostFirst_WithTheRestWithoutAProduct()
    {
        var inventory = HoldInventory.From(
            Document([(Jug, Centre), (Crimp, Centre), (Jug, Right), (Jug, Centre), (null, Right), (Pinch, Centre)]),
            [Centre, Right]);

        Assert.Equal([(Jug, 3), (Crimp, 1), (Pinch, 1)], inventory.Groups.Select(g => (g.Product, g.Count)));
        Assert.Equal(1, inventory.Unassigned!.Count);
        Assert.Equal((6, 3), (inventory.HoldCount, inventory.ProductCount));
        Assert.Equal(["Euro Holds", "Kilter"], inventory.Manufacturers);
    }

    [Fact]
    public void EachGroup_SaysHowManyOnEachPanel_ByThePanelsName()
    {
        var inventory = HoldInventory.From(Document([(Jug, Centre), (Jug, Right), (Jug, Centre), (Jug, null)]), [Centre, Right]);

        Assert.Equal(
            [new("Centre panel", 2), new("Not on a photo", 1), new("Right panel", 1)],
            inventory.Groups.Single().Panels);
    }

    [Fact]
    public void AWallOfOnePhoto_ListsNoPanels()
    {
        Assert.Empty(HoldInventory.From(Document([(Jug, Centre)]), [Centre]).Groups.Single().Panels);
        Assert.Empty(HoldInventory.From(Document([(Jug, null)]), []).Groups.Single().Panels);
    }

    [Fact]
    public void KeptHolds_AreLeftOut_AsTheWallViewLeavesThemOut()
    {
        var document = Document([(Jug, Centre), (Jug, Centre)]);
        document = document with { Holds = [document.Holds[0], document.Holds[1] with { Kept = true }] };

        var inventory = HoldInventory.From(document, [Centre]);

        Assert.Equal((1, 1), (inventory.HoldCount, inventory.Groups.Single().Count));
    }

    [Fact]
    public void AHoldNamingAProductTheDocumentDoesNotList_CountsAsWithoutAProduct()
    {
        var document = Document([(Jug, Centre)]) with { Products = [] };

        var inventory = HoldInventory.From(document, [Centre]);

        Assert.Empty(inventory.Groups);
        Assert.Equal(1, inventory.Unassigned!.Count);
    }

    [Fact]
    public void Sorting_ByFewest_OrByName_AndFiltering_ByManufacturer()
    {
        var inventory = HoldInventory.From(Document([(Jug, Centre), (Jug, Centre), (Crimp, Centre), (Pinch, Centre), (Pinch, Centre), (Pinch, Centre)]), [Centre]);

        Assert.Equal([Pinch, Jug, Crimp], inventory.Shown(null, HoldInventorySort.MostFirst).Select(g => g.Product));
        Assert.Equal([Crimp, Jug, Pinch], inventory.Shown(null, HoldInventorySort.FewestFirst).Select(g => g.Product));
        Assert.Equal([Crimp, Jug, Pinch], inventory.Shown(string.Empty, HoldInventorySort.Name).Select(g => g.Product));
        Assert.Equal([Jug, Crimp], inventory.Shown("euro holds", HoldInventorySort.MostFirst).Select(g => g.Product));
        Assert.Empty(inventory.Shown("Nobody", HoldInventorySort.MostFirst));
    }

    [Fact]
    public void AWallWithoutHolds_IsEmpty_AndOneWithoutProducts_HasOnlyTheRest()
    {
        Assert.True(HoldInventory.From(null, null).IsEmpty);
        Assert.True(HoldInventory.From(Document([]), [Centre]).IsEmpty);

        var none = HoldInventory.From(Document([(null, Centre), (null, Centre)]), [Centre]);
        Assert.False(none.IsEmpty);
        Assert.Equal((0, 0, 2), (none.ProductCount, none.Manufacturers.Count, none.Unassigned!.Count));
    }

    internal static HoldsDocument Document(IReadOnlyList<(HoldsDocumentProduct? Product, WallDocumentPanel? Panel)> holds)
    {
        var rows = holds.Select(h => new HoldsDocumentHold(
            Guid.NewGuid(), h.Panel?.Id, 0, 0.5, 0.5, 0.02, null, "Hold", null, false, h.Panel is null, false, null, null, null, null,
            Product: h.Product?.Id)).ToList();
        var products = holds.Select(h => h.Product).OfType<HoldsDocumentProduct>().Distinct().ToList();
        return new HoldsDocument(1, Guid.NewGuid(), 0, rows, products.Count == 0 ? null : products);
    }
}
