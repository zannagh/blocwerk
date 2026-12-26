// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.VirtualHoldKit;

namespace Blocwerk.Core.Tests;

/// <summary>"Make them one": what was known about the detected hold is not lost with its row.</summary>
public sealed class VirtualHoldMergeKeepsTests
{
    [Fact]
    public async Task TheDetectedHoldsLinksAndValues_MoveOntoTheHoldThatStays()
    {
        using var f = await SeedAsync();
        var product = await AddProductAsync(f);
        await ChangeAsync(f, f.Centre.Id, h =>
        {
            (h.Name, h.HandType, h.IsOnKickboard, h.HoldProductId) = ("Big Jug", HoldHandType.Jug, true, product);
            (h.PullDx, h.PullDy, h.SqueezeDx, h.SqueezeDy) = (0, 0.03, 0.02, 0);
        });
        var id = await AddVirtualAsync(f);
        var neighbour = await AddNeighbourAsync(f, await AddPanelAsync(f), f.Centre.Id);

        await f.Harness.WallService.MergeVirtualHoldAsync(id, f.Centre.Id);

        var kept = (await FindAsync(f.Harness, id))!;
        Assert.Equal(("Big Jug", HoldHandType.Jug, true, product), (kept.Name, kept.HandType, kept.IsOnKickboard, kept.HoldProductId));
        Assert.Equal((0, 0.03, 0.02, 0), (kept.PullDx, kept.PullDy, kept.SqueezeDx, kept.SqueezeDy));
        Assert.Equal([(id, neighbour)], await LinksAsync(f));
        Assert.Null(await FindAsync(f.Harness, f.Centre.Id));
    }

    [Fact]
    public async Task WhatTheHoldThatStaysHasItself_Stays()
    {
        using var f = await SeedAsync();
        await ChangeAsync(f, f.Centre.Id, h => (h.Name, h.Material, h.PullDx, h.PullDy) = ("Detected", null, 0, 0.03));
        var id = await AddVirtualAsync(f, change: h => (h.Name, h.Material, h.PullDx, h.PullDy) = ("Mine", HoldMaterial.Wood, 0.04, 0));

        await f.Harness.WallService.MergeVirtualHoldAsync(id, f.Centre.Id);

        var kept = (await FindAsync(f.Harness, id))!;
        Assert.Equal(("Mine", HoldMaterial.Wood, 0.04, 0), (kept.Name, kept.Material, kept.PullDx, kept.PullDy));
    }

    [Fact]
    public async Task BothLinkedToDifferentHoldsOfOnePhoto_IsRefused_AndNothingChanges()
    {
        using var f = await SeedAsync();
        var id = await AddVirtualAsync(f);
        var panel = await AddPanelAsync(f);
        await AddNeighbourAsync(f, panel, f.Centre.Id);
        await AddNeighbourAsync(f, panel, id);

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => f.Harness.WallService.MergeVirtualHoldAsync(id, f.Centre.Id));

        Assert.StartsWith("Both holds are linked to different holds on another photo", refused.Message);
        Assert.True((await FindAsync(f.Harness, id))!.IsVirtual);
        Assert.NotNull(await FindAsync(f.Harness, f.Centre.Id));
        Assert.Equal(2, (await LinksAsync(f)).Count);
    }

    private static async Task<PanelCropFixture> SeedAsync()
    {
        var f = new PanelCropFixture();
        await f.SeedAsync();
        await using var db = f.Harness.CreateContext();
        await db.HoldLinks.ExecuteDeleteAsync();
        return f;
    }

    private static async Task ChangeAsync(PanelCropFixture f, Guid id, Action<Hold> change)
    {
        await using var db = f.Harness.CreateContext();
        change(await db.Holds.SingleAsync(h => h.Id == id));
        await db.SaveChangesAsync();
    }

    private static async Task<Guid> AddProductAsync(PanelCropFixture f)
    {
        var maker = new HoldManufacturer { Name = "Euro Holds", CreatedByUserId = f.Harness.Owner.Id };
        var product = new HoldProduct { ManufacturerId = maker.Id, Name = "Jug", CreatedByUserId = f.Harness.Owner.Id };
        await using var db = f.Harness.CreateContext();
        db.AddRange(maker, product);
        await db.SaveChangesAsync();
        return product.Id;
    }

    private static async Task<Guid> AddPanelAsync(PanelCropFixture f)
    {
        var panel = new WallPanel { WallId = f.Harness.WallId, Col = 7, Row = 0, Generation = 0, Photo = [1], PhotoContentType = "image/jpeg" };
        await using var db = f.Harness.CreateContext();
        db.WallPanels.Add(panel);
        await db.SaveChangesAsync();
        return panel.Id;
    }

    /// <summary>A hold on the photo beside, linked to <paramref name="linkedTo"/>.</summary>
    private static async Task<Guid> AddNeighbourAsync(PanelCropFixture f, Guid panelId, Guid linkedTo)
    {
        var hold = new Hold { WallId = f.Harness.WallId, WallPanelId = panelId, X = 0.1, Y = 0.3, Radius = 0.02, Generation = 0 };
        await using var db = f.Harness.CreateContext();
        db.Holds.Add(hold);
        db.HoldLinks.Add(new HoldLink { WallId = f.Harness.WallId, HoldAId = linkedTo, HoldBId = hold.Id });
        await db.SaveChangesAsync();
        return hold.Id;
    }

    private static async Task<List<(Guid A, Guid B)>> LinksAsync(PanelCropFixture f)
    {
        await using var db = f.Harness.CreateContext();
        return [.. (await db.HoldLinks.AsNoTracking().ToListAsync()).Select(l => (l.HoldAId, l.HoldBId))];
    }
}
