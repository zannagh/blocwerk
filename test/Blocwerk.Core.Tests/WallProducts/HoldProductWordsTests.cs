// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Components.Pages.Administration;
using Blocwerk.Web.Components.Shared.HoldTools;
using Microsoft.AspNetCore.Components;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>What the product pages say, and that the walls' changes are read again after a change elsewhere.</summary>
public sealed class HoldProductWordsTests
{
    private static readonly HoldProductView Product =
        new(Guid.NewGuid(), Guid.NewGuid(), "Euro Holds", "Crimp", null, null);

    [Fact]
    public void AWaitingProduct_IsNotSaidToBeSeenByItsReaderOnly()
    {
        var said = HoldProductStatus.Of(Product with { Approval = HoldApproval.Waiting })!;

        Assert.Contains("other walls", said);
        Assert.DoesNotContain("only you", said);
    }

    [Fact]
    public async Task TheWallsChanges_NameRegionsInWords_AndAreReadAgainAfterThePageReads()
    {
        var pages = new ProductPages();
        var wall = Product with { Prices = [new HoldPrice(HoldPriceRegion.UnitedKingdom, 80m, "GBP")] };
        var change = new WallProductChange(Guid.NewGuid(), "Cellar", Product, wall, WallProductFields.Prices, "Sam", default!);
        pages.Admin.WallChangesAsync().Returns(new[] { change }, Array.Empty<WallProductChange>());
        var renderer = await pages.OpenAsync<HoldWallChanges>(new() { ["Stamp"] = 1 });
        var first = (await renderer.ReadAsync()).Html;

        await renderer.GiveAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { ["Stamp"] = 2 }));

        Assert.Contains("UK: &#xA3;80", first);
        Assert.DoesNotContain("UnitedKingdom", first);
        Assert.Contains("No wall has a change waiting.", (await renderer.ReadAsync()).Html);
    }
}
