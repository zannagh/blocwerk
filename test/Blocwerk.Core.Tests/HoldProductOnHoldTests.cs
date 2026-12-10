// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A hold's shared product (<see cref="Hold.HoldProductId"/>): set and cleared by an edit, kept when an edit leaves it
/// out, lost when the hold is marked changed, copied by the pipette, and read by the holds document and the app.
/// </summary>
public sealed class HoldProductOnHoldTests
{
    [Fact]
    public async Task AnEdit_SetsTheProduct_CountsTheRevision_KeepsItWhenLeftOut_AndClearsItOnNull()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        var product = await HoldProductServiceTests.Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");
        var revision = (await ReadAsync(h, hold.Id)).Revision;

        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Product = FieldUpdate<Guid?>.Set(product.Id) });
        Assert.Equal((product.Id, revision + 1), ((await ReadAsync(h, hold.Id)).HoldProductId, (await ReadAsync(h, hold.Id)).Revision));

        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Color = "red" });
        Assert.Equal(product.Id, (await ReadAsync(h, hold.Id)).HoldProductId);

        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Product = FieldUpdate<Guid?>.Set(null) });
        Assert.Null((await ReadAsync(h, hold.Id)).HoldProductId);
    }

    [Fact]
    public async Task AnUnknownProduct_IsRefused()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];

        await Assert.ThrowsAsync<UserFacingException>(() =>
            h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Product = FieldUpdate<Guid?>.Set(Guid.NewGuid()) }));
    }

    [Fact]
    public async Task MarkingTheHoldChanged_ClearsTheProduct()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        var product = await HoldProductServiceTests.Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");
        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Product = FieldUpdate<Guid?>.Set(product.Id) });

        await h.WallService.MarkHoldModifiedAsync(hold.Id);

        Assert.Null((await ReadAsync(h, hold.Id)).HoldProductId);
    }

    [Fact]
    public async Task TheHoldsDocument_NamesTheProduct_AndListsIt()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 2);
        var products = HoldProductServiceTests.Service(h);

        // An app admin's product is approved at once, so the document shows its link (HoldProductApprovalTests).
        await HoldProductServiceTests.MakeAppAdminAsync(h, h.ActingUser);
        var product = await products.EnsureAsync(h.WallId, "Euro Holds", "Jug");
        await products.UpdateAsync(product.Id, "Jug", "https://example.com/jug");
        await h.WallService.UpdateHoldAsync(holds[0].Id, Edit(holds[0]) with { Product = FieldUpdate<Guid?>.Set(product.Id) });

        await using var db = h.CreateContext();
        var document = await HoldsDocumentBuilder.BuildAsync(db, h.WallId, default);

        Assert.Equal(product.Id, document!.Holds.Single(d => d.Id == holds[0].Id).Product);
        Assert.Null(document.Holds.Single(d => d.Id == holds[1].Id).Product);
        var listed = Assert.Single(document.Products!);
        Assert.Equal(("Euro Holds", "Jug", "https://example.com/jug"), (listed.Manufacturer, listed.Name, listed.BuyUrl));
    }

    [Fact]
    public void ThePipette_CopiesTheProduct_OnlyWhenTicked()
    {
        var productId = Guid.NewGuid();
        var source = new Hold { HoldProductId = productId, Color = "red" };
        var target = new Hold { Color = "blue" };

        Assert.True(HoldStamp.From(source, HoldStampProperty.Color).ApplyTo(target));
        Assert.Null(target.HoldProductId);
        Assert.True(HoldStamp.From(source, HoldStampProperty.Product).ApplyTo(target));
        Assert.Equal(productId, target.HoldProductId);
    }

    [Fact]
    public void TheAppsPanelRead_NamesTheProduct()
    {
        var productId = Guid.NewGuid();

        Assert.Equal(productId, DevicePanelHold.From(new Hold { HoldProductId = productId }).ProductId);
    }

    [Fact]
    public async Task ANewHold_IsSavedWithItsProduct()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var product = await HoldProductServiceTests.Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");

        var added = await h.WallService.AddHoldAsync(h.WallId, 0.4, 0.4, 0.02, null, productId: product.Id);

        Assert.Equal(product.Id, (await ReadAsync(h, added.Id)).HoldProductId);
    }

    [Fact]
    public void AMerge_FillsTheProduct_LinkReconciliationSharesIt_AndTheUndoPrintLeavesItOut()
    {
        var productId = Guid.NewGuid();
        var kept = new Hold();
        Blocwerk.Core.Detection.Outlines.HoldMergeRules.MergeFlags(kept, new Hold { HoldProductId = productId });
        Assert.Equal(productId, kept.HoldProductId);

        var twin = new Hold();
        LinkedHoldSyncRules.Apply([kept, twin], new HoldSyncReport());
        Assert.Equal(productId, twin.HoldProductId);

        var print = Blocwerk.Core.WallUndo.WallStateReader.Print(twin);
        twin.HoldProductId = null;
        // A merge repoints holds on every wall; that is no edit that should block undoing an earlier wall update.
        Assert.Equal(print, Blocwerk.Core.WallUndo.WallStateReader.Print(twin));
    }

    private static HoldEdit Edit(Hold hold) => new() { X = hold.X, Y = hold.Y, Radius = hold.Radius };

    private static async Task<Hold> ReadAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Holds.AsNoTracking().SingleAsync(x => x.Id == id);
    }
}
