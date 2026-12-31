// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>Before an app admin confirms a merge he reads what differs, what moves and what goes; reading changes nothing.</summary>
public sealed class WallProductMergePreviewTests
{
    [Fact]
    public async Task ItSaysWhatDiffers_AndHowManyHoldsOnHowManyWallsLoseTheirSetName()
    {
        using var s = await WallProductScene.CreateAsync();
        var (into, _) = await WallProductMergeTests.OtherProductAsync(s, "A");
        await using (var db = s.H.DbContextFactory.CreateDbContext())
        {
            db.CurrentUserId = Guid.Empty;
            (await db.HoldProducts.SingleAsync(p => p.Id == into)).BuyUrl = "https://kept.example/";
            var goes = await db.HoldProducts.SingleAsync(p => p.Id == s.ProductId);
            goes.OpenProposal();
            goes.ProposedName = "Proposed";
            await db.SaveChangesAsync();
        }

        var preview = await WallProductQueueTests.Admin(s).PreviewProductMergeAsync(s.ProductId, into);

        var link = Assert.Single(preview.Differences, d => d.Field == WallProductFields.BuyUrl);
        Assert.Equal(("https://kept.example/", "https://shared.example/"), (link.Stays, link.Goes));
        Assert.Equal((2, 1, 1, 1), (preview.Holds, preview.HoldWalls, preview.HoldsLosingName, preview.Walls));
        Assert.Contains(preview.Notes, n => n.Contains("waits for approval"));
        Assert.Equal((s.ProductId, B), await HoldAsync(s, 1));
    }

    [Fact]
    public async Task AManufacturerMergeSaysItToo()
    {
        using var s = await WallProductScene.CreateAsync();
        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);
        var twin = await HoldProductServiceTests.Service(s.H).EnsureAsync(s.H.WallId, "Other Maker", "Crimp");
        await using (var db = s.H.DbContextFactory.CreateDbContext())
        {
            db.CurrentUserId = Guid.Empty;
            var kept = await db.HoldProducts.SingleAsync(p => p.Id == twin.Id);
            (kept.Approval, kept.BuyUrl) = (Enums.HoldApproval.Approved, "https://kept.example/");
            (await db.HoldManufacturers.SingleAsync(m => m.Id == twin.ManufacturerId)).Approval = Enums.HoldApproval.Approved;
            await db.SaveChangesAsync();
        }

        var from = (await HoldProductServiceTests.Service(s.H).GetAsync(s.ProductId))!.ManufacturerId;
        var preview = await WallProductQueueTests.Admin(s).PreviewManufacturerMergeAsync(from, twin.ManufacturerId);

        Assert.Equal((2, 1, 0), (preview.Holds, preview.HoldWalls, preview.HoldsLosingName));
        Assert.Contains(preview.Notes, n => n.Contains("buy link (https://shared.example/)"));
        Assert.Equal((s.ProductId, A), await HoldAsync(s, 0));
    }

    private static async Task<(Guid?, Guid?)> HoldAsync(WallProductScene s, int index)
    {
        var hold = await s.HoldAsync(s.Holds[index].Id);
        return (hold.HoldProductId, hold.SetMemberId);
    }
}
