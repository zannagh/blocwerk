// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Tests.EditorCopies;
using Blocwerk.Shared.Ui.Inventory;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>Coming back from a product's form, the inventory is sorted and filtered as it was left.</summary>
public sealed class HoldInventoryStaysTests
{
    [Fact]
    public async Task SortMakerAndRegion_AreKept_WhenTheHoldsAreReadAgain()
    {
        var pages = new ProductPages();
        var renderer = await pages.OpenAsync<HoldInventoryList>(new() { [nameof(HoldInventoryList.Holds)] = Read() });
        string[] chosen = ["Name", "Switzerland", "Second Holds"];
        for (var i = 0; i < chosen.Length; i++)
        {
            await renderer.FireAsync(Selects(await renderer.ReadAsync())[i], "change", new ChangeEventArgs { Value = chosen[i] });
        }

        await renderer.GiveAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(HoldInventoryList.Holds)] = Read() }));

        Assert.Equal(chosen, Selects(await renderer.ReadAsync()).Select(e => e["value"]));
    }

    private static List<LiveElement> Selects(LivePage page) => [.. page.Elements.Where(e => e.Tag == "select")];

    private static HoldsDocument Read()
    {
        HoldsDocumentProduct[] products =
        [
            Product(new Guid("11111111-1111-1111-1111-111111111111"), "First Holds"),
            Product(new Guid("22222222-2222-2222-2222-222222222222"), "Second Holds"),
        ];
        HoldsDocumentHold[] holds = [.. products.Select(p => new HoldsDocumentHold(
            Guid.NewGuid(), null, 1, 0.5, 0.5, 0.02, null, "Jug", null, false, false, false, null, null, null, null, Product: p.Id))];
        return new HoldsDocument(1, Guid.NewGuid(), 1, holds, products);
    }

    private static HoldsDocumentProduct Product(Guid id, string maker) => new(
        id, maker, "Crimp", null, null, ["Bolt"], [], [new HoldsDocumentPrice("Eu", 89m, "EUR"), new HoldsDocumentPrice("Switzerland", 95m, "CHF")]);
}
