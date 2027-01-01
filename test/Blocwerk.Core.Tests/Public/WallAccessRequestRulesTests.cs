// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Public;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using static Blocwerk.Core.Tests.Public.AccessRequestKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Who may ask, how often, and what a request keeps: the requester's side of Request Access.</summary>
public sealed class WallAccessRequestRulesTests
{
    [Fact]
    public async Task ASignedInStranger_AsksOnce_AndAnotherAskWhileItWaitsChangesNothing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var sam = await StrangerAsync(h, "sam");
        var service = ServiceAs(h, sam);

        Assert.Equal(AccessRequestPhase.CanRequest, (await service.MyStateAsync(h.WallId)).Phase);
        Assert.Equal(AccessRequestPhase.Pending, (await service.RequestAsync(h.WallId, "  Sundays  ", null, showsAccount: true)).Phase);
        Assert.Equal(AccessRequestPhase.Pending, (await service.RequestAsync(h.WallId, "again", null, showsAccount: true)).Phase);

        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal("Sundays", row.Note);
        Assert.Equal(sam.Id, row.UserId);
    }

    [Fact]
    public async Task Anonymous_IsRefused_AndLeavesNoRow()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var service = ServiceAs(h, null);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RequestAsync(h.WallId, null, null, showsAccount: true));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.MyStateAsync(h.WallId));
        Assert.Empty(await RowsAsync(h));
    }

    [Fact]
    public async Task AWallThatIsNotPublicNow_TakesNoRequest_WhateverTheReason()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var sam = await StrangerAsync(h, "sam");

        // Private; flagged with the switch off; flagged but in update mode; flagged but the demo.
        await Assert.ThrowsAsync<AccessRequestsUnavailableException>(() => ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true));
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        await Assert.ThrowsAsync<AccessRequestsUnavailableException>(
            () => ServiceAs(h, sam, publicWalls: Blocwerk.Core.Access.PublicWallsSwitch.Off).RequestAsync(h.WallId, null, null, showsAccount: true));
        await PublicReadKit.UpdateModeAsync(h, h.WallId, true);
        await Assert.ThrowsAsync<AccessRequestsUnavailableException>(() => ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true));
        await PublicReadKit.UpdateModeAsync(h, h.WallId, false);
        await using (var db = h.CreateContext())
        {
            await db.Walls.Where(w => w.Id == h.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsDemo, true));
        }

        await Assert.ThrowsAsync<AccessRequestsUnavailableException>(() => ServiceAs(h, sam).RequestAsync(h.WallId, null, null, showsAccount: true));
        Assert.Empty(await RowsAsync(h));
    }

    [Fact]
    public async Task AMember_IsToldSo_AndAKioskTabletIsRefused()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var kiosk = Substitute.For<Blocwerk.Core.Abstractions.IKioskContext>();
        kiosk.IsKiosk.Returns(true);

        Assert.Equal(AccessRequestPhase.AlreadyMember, (await ServiceAs(h, member).RequestAsync(h.WallId, null, null, showsAccount: true)).Phase);
        var sam = await StrangerAsync(h, "sam");
        await Assert.ThrowsAnyAsync<Exception>(() => ServiceAs(h, sam, kiosk: kiosk).RequestAsync(h.WallId, null, null, showsAccount: true));
        Assert.Empty(await RowsAsync(h));
    }

    [Fact]
    public async Task AnAccount_MayMakeFiveNewRequestsADay_AndTheSixthIsRefused_UntilTheDayIsOver()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var sam = await StrangerAsync(h, "sam");
        var clock = new MovableClock(Start);
        var service = ServiceAs(h, sam, clock);
        for (var i = 0; i < AccessRequestRules.NewPerAccountPerDay; i++)
        {
            await service.RequestAsync(await PublicWallAsync(h), null, null, showsAccount: true);
        }

        await Assert.ThrowsAsync<AccessRequestLimitException>(async () => await service.RequestAsync(await PublicWallAsync(h), null, null, showsAccount: true));
        clock.Now = Start.AddHours(25);
        Assert.Equal(AccessRequestPhase.Pending, (await service.RequestAsync(await PublicWallAsync(h), null, null, showsAccount: true)).Phase);
    }

    [Fact]
    public async Task AWall_TakesFiftyOpenRequests_ThenIsNotTakingRequestsRightNow()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        for (var i = 0; i < AccessRequestRules.PendingPerWall; i++)
        {
            await ServiceAs(h, await StrangerAsync(h, "p" + i)).RequestAsync(h.WallId, null, null, showsAccount: true);
        }

        var late = await StrangerAsync(h, "late");
        Assert.Equal(AccessRequestPhase.NotTakingRequests, (await ServiceAs(h, late).RequestAsync(h.WallId, null, null, showsAccount: true)).Phase);
        Assert.Equal(AccessRequestPhase.NotTakingRequests, (await ServiceAs(h, late).MyStateAsync(h.WallId)).Phase);
        Assert.Equal(AccessRequestRules.PendingPerWall, (await RowsAsync(h)).Count);
    }

    [Fact]
    public async Task ADeclinedRequest_CannotBeSentAgainForThirtyDays_AndReadsNotAccepted()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var sam = await StrangerAsync(h, "sam");
        var clock = new MovableClock(Start);
        await ServiceAs(h, sam, clock).RequestAsync(h.WallId, null, null, showsAccount: true);
        await ServiceAs(h, h.Owner, clock).DecideAsync(h.WallId, await PendingIdAsync(h, sam.Id), AccessRequestAction.Decline);

        var asSam = ServiceAs(h, sam, clock);
        Assert.Equal(AccessRequestPhase.NotAccepted, (await asSam.MyStateAsync(h.WallId)).Phase);
        clock.Now = Start.AddDays(29);
        Assert.Equal(AccessRequestPhase.NotAccepted, (await asSam.RequestAsync(h.WallId, null, null, showsAccount: true)).Phase);
        Assert.Single(await RowsAsync(h));
        clock.Now = Start.AddDays(31);
        Assert.Equal(AccessRequestPhase.Pending, (await asSam.RequestAsync(h.WallId, null, null, showsAccount: true)).Phase);
        Assert.Equal(2, (await RowsAsync(h)).Count);
    }

    [Fact]
    public async Task DeclineAndBlock_ReadsLikeADecline_AndNeverLetsTheRequesterAskThatWallAgain()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var sam = await StrangerAsync(h, "sam");
        var clock = new MovableClock(Start);
        await ServiceAs(h, sam, clock).RequestAsync(h.WallId, null, null, showsAccount: true);
        await ServiceAs(h, h.Owner, clock).DecideAsync(h.WallId, await PendingIdAsync(h, sam.Id), AccessRequestAction.DeclineAndBlock);

        clock.Now = Start.AddDays(400);
        Assert.Equal(AccessRequestPhase.NotAccepted, (await ServiceAs(h, sam, clock).RequestAsync(h.WallId, null, null, showsAccount: true)).Phase);

        // Another wall is not affected by the block.
        Assert.Equal(AccessRequestPhase.Pending, (await ServiceAs(h, sam, clock).RequestAsync(await PublicWallAsync(h), null, null, showsAccount: true)).Phase);
    }

    [Fact]
    public async Task TheNoteAndTheName_AreLimitedAndFiltered_AndAnEmptyOneIsNothing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var sam = await StrangerAsync(h, "sam");
        var service = ServiceAs(h, sam);
        var previous = ProhibitedWordList.Current;
        ProhibitedWordList.Current = new ProhibitedWordList("grumble");
        try
        {
            await Assert.ThrowsAsync<UserFacingException>(() => service.RequestAsync(h.WallId, new string('x', 281), null));
            await Assert.ThrowsAsync<UserFacingException>(() => service.RequestAsync(h.WallId, null, new string('x', 41)));
            await Assert.ThrowsAsync<UserFacingException>(() => service.RequestAsync(h.WallId, "what a Grumble", null, showsAccount: true));
            await Assert.ThrowsAsync<UserFacingException>(() => service.RequestAsync(h.WallId, null, "grumble"));
            Assert.Empty(await RowsAsync(h));
            await service.RequestAsync(h.WallId, new string('x', 280), "  ", showsAccount: true);
        }
        finally
        {
            ProhibitedWordList.Current = previous;
        }

        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal(280, row.Note!.Length);
        Assert.Null(row.ShownName);
    }
}
