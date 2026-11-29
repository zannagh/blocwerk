// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Visits;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.View3DSessions;

/// <summary>
/// The 3D view links: used once, within a minute, on their own wall, while their member is still on it; the visit lasts
/// an hour; a boulder from another wall makes no link; and they never count against the visitor-link limit.
/// </summary>
public sealed class View3DSessionStoreTests
{
    [Fact]
    public async Task ALink_IsUsedOnce_AndGrantsAnHourOf3DViewForItsMember()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        var boulder = await VisitFixture.SeedBoulderAsync(harness, f.WallId);
        var link = await f.CreateAsync(boulder);

        var redemption = await f.Store.RedeemAsync(link!.LinkId, link.Token, f.WallId);

        Assert.NotNull(redemption);
        Assert.Equal(WallVisitScope.View3D, redemption.Grant.Scope);
        Assert.Equal(f.Member.Id, redemption.Grant.CreatorId);
        Assert.Equal(boulder, redemption.BoulderId);
        Assert.True(redemption.Grant.ExpiresAt <= f.Clock.GetUtcNow() + View3DSessionStore.ViewLifetime);
        Assert.Null(await f.Store.RedeemAsync(link.LinkId, link.Token, f.WallId));
    }

    [Fact]
    public async Task ALinkPastItsMinute_IsRefused()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        var link = await f.CreateAsync();

        f.Clock.Advance(View3DSessionStore.RedeemWindow + TimeSpan.FromSeconds(1));

        Assert.Null(await f.Store.RedeemAsync(link!.LinkId, link.Token, f.WallId));
    }

    [Fact]
    public async Task ALinkOnAnotherWallOrWithAnotherToken_IsRefused()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        var link = await f.CreateAsync();

        Assert.Null(await f.Store.RedeemAsync(link!.LinkId, link.Token, Guid.NewGuid()));
        Assert.Null(await f.Store.RedeemAsync(link.LinkId, link.Token + "x", f.WallId));
        Assert.NotNull(await f.Store.RedeemAsync(link.LinkId, link.Token, f.WallId));
    }

    [Fact]
    public async Task AMemberWhoLeft_CannotUseTheLink_AndTheirVisitStopsCounting()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        var used = await f.CreateAsync();
        var redemption = await f.Store.RedeemAsync(used!.LinkId, used.Token, f.WallId);
        var unused = await f.CreateAsync();

        await f.RemoveMemberAsync();

        Assert.Null(await f.Store.RedeemAsync(unused!.LinkId, unused.Token, f.WallId));
        Assert.False(await new VisitGrantCheck(harness.RootContextFactory).IsLiveAsync(redemption!.Grant));
    }

    [Fact]
    public async Task ARevokedDeviceKey_RefusesTheLink_AndEndsTheVisit()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        var used = await f.CreateAsync();
        var redemption = await f.Store.RedeemAsync(used!.LinkId, used.Token, f.WallId);
        var unused = await f.CreateAsync();

        await f.RevokeDeviceKeyAsync();

        Assert.Null(await f.Store.RedeemAsync(unused!.LinkId, unused.Token, f.WallId));
        Assert.False(await new VisitGrantCheck(harness.RootContextFactory).IsLiveAsync(redemption!.Grant));
    }

    [Fact]
    public async Task AMember_HoldsAtMostTenLiveSessions()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        for (var i = 0; i < View3DSessionStore.MaxLiveSessions; i++)
        {
            Assert.NotNull(await f.CreateAsync());
        }

        await Assert.ThrowsAsync<View3DSessionLimitException>(() => f.CreateAsync());

        f.Clock.Advance(View3DSessionStore.RedeemWindow + TimeSpan.FromSeconds(1));
        Assert.NotNull(await f.CreateAsync());
    }

    [Fact]
    public async Task ABoulderOfAnotherWall_MakesNoLink()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        var otherWall = await VisitFixture.SeedOtherWallAsync(harness);
        var foreign = await VisitFixture.SeedBoulderAsync(harness, otherWall);

        Assert.Null(await f.CreateAsync(foreign));
    }

    [Fact]
    public async Task ThreeDLinks_AreNotVisitorLinks()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        var link = await f.CreateAsync();
        var visits = VisitFixture.Service(harness, new VisitTestClock(f.Clock.GetUtcNow()));

        Assert.Equal(VisitLinkStatus.NotFound, (await visits.LookUpAsync(link!.Token)).Status);
        Assert.Null(await visits.RedeemAsync(link.Token, Guid.NewGuid()));
        await using var db = harness.CreateContext();
        Assert.Equal(WallVisitScope.View3D, (await db.WallVisitLinks.SingleAsync()).Scope);
    }
}
