// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>Merging two products moves walls' own versions along and keeps holds on the set name they had.</summary>
public sealed class WallProductMergeTests
{
    [Fact]
    public async Task HoldsFollowByName_AndTheWallsOwnVersionMovesAlong()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.H.WallId, Link("https://ours.example/"));
        var (into, a) = await OtherProductAsync(s, "A", "B");

        var moved = await WallProductQueueTests.Admin(s).MergeProductsAsync(s.ProductId, into);

        Assert.Equal(2, moved);
        var hold = await s.HoldAsync(s.Holds[0].Id);
        Assert.Equal((into, a), (hold.HoldProductId, hold.SetMemberId));
        Assert.Equal("https://ours.example/", (await s.Walls().GetAsync(s.H.WallId, into))!.BuyUrl);
    }

    [Fact]
    public async Task ANameTheKeptSetLacks_IsAskedFirst_AndNothingIsMergedUntilThen()
    {
        using var s = await WallProductScene.CreateAsync();
        var (into, a) = await OtherProductAsync(s, "A");

        var refused = await Assert.ThrowsAsync<HoldSetNamesWouldBeLostException>(
            () => WallProductQueueTests.Admin(s).MergeProductsAsync(s.ProductId, into));
        Assert.Equal(1, refused.Holds);
        Assert.Equal(s.ProductId, (await s.HoldAsync(s.Holds[0].Id)).HoldProductId);

        await WallProductQueueTests.Admin(s).MergeProductsAsync(s.ProductId, into, confirmedLosses: 1);
        Assert.Equal(a, (await s.HoldAsync(s.Holds[0].Id)).SetMemberId);
        Assert.Null((await s.HoldAsync(s.Holds[1].Id)).SetMemberId);
    }

    [Fact]
    public async Task WhereTheTwoDiffer_TheAdminPicks_AndWhatOneLacksIsFilled()
    {
        using var s = await WallProductScene.CreateAsync();
        var (into, _) = await OtherProductAsync(s, "A", "B");
        await using (var db = s.H.DbContextFactory.CreateDbContext())
        {
            db.CurrentUserId = Guid.Empty;
            var kept = await db.HoldProducts.SingleAsync(p => p.Id == into);
            (kept.BuyUrl, kept.SetMembers) = ("https://kept.example/", kept.SetMembers);
            (await db.HoldProducts.SingleAsync(p => p.Id == s.ProductId)).Mounts = HoldMounts.Bolt;
            await db.SaveChangesAsync();
        }

        var admin = WallProductQueueTests.Admin(s);
        Assert.Equal(WallProductFields.BuyUrl, await admin.MergeDifferencesAsync(s.ProductId, into));
        await admin.MergeProductsAsync(s.ProductId, into, WallProductFields.BuyUrl);

        var merged = (await HoldProductServiceTests.Service(s.H).GetAsync(into))!;
        Assert.Equal(("https://shared.example/", HoldMounts.Bolt), (merged.BuyUrl, merged.Mounts));
    }

    [Fact]
    public async Task AWallWithAVersionOfBoth_KeepsTheKeptOnes_AndItsHoldsStayOnASetItHas()
    {
        using var s = await WallProductScene.CreateAsync();
        var (into, _) = await OtherProductAsync(s, "A", "B");
        await s.ChangeAsync(s.H.WallId, Link("https://merged.example/"));
        await s.ChangeAsync(s.H.WallId, Set(new(A, "Small"), new(B, "B")));
        await s.Walls().UpdateAsync(s.H.WallId, into, Link("https://kept.example/"), null);

        await WallProductQueueTests.Admin(s).MergeProductsAsync(s.ProductId, into);

        var seen = (await s.Walls().GetAsync(s.H.WallId, into))!;
        var hold = await s.HoldAsync(s.Holds[0].Id);
        Assert.Equal("https://kept.example/", seen.BuyUrl);
        Assert.Equal("Small", Assert.Single(seen.SetMembers, m => m.Id == hold.SetMemberId).Name);
    }

    // A second approved product of the same maker with a set of these names, and the id of its first name.
    internal static async Task<(Guid Id, Guid First)> OtherProductAsync(WallProductScene s, params string[] names)
    {
        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);
        var added = await HoldProductServiceTests.Service(s.H).EnsureAsync(s.H.WallId, "Euro Holds", "Crimp 2");
        var members = names.Select(n => new HoldSetMember(Guid.NewGuid(), n)).ToList();
        await using var db = s.H.DbContextFactory.CreateDbContext();
        db.CurrentUserId = Guid.Empty;
        var row = await db.HoldProducts.SingleAsync(p => p.Id == added.Id);
        (row.Approval, row.SetMembers) = (HoldApproval.Approved, members);
        await db.SaveChangesAsync();
        return (added.Id, members[0].Id);
    }
}
