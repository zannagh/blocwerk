// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Allowances;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Asking for another home wall, and an app admin's answer.</summary>
public sealed class WallRequestTests
{
    [Fact]
    public async Task AYes_AllowsOneMoreThanTheyOwn_AlsoForWhoeverHasMoreThanTheLimit()
    {
        using var h = new WallTestHarness();
        var (sam, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        await AddWallsAsync(h, sam, 4);
        var push = Substitute.For<IPushNotificationService>();

        var asked = await ServiceAs(h, sam, push: push).AskAsync("  A board in the cellar. ");
        await push.Received(1).NotifyWallRequestedAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { admin.Id })));
        var waiting = Assert.Single(await ServiceAs(h, admin).WaitingAsync());
        Assert.Equal(("A board in the cellar.", "sam", 4), (waiting.Reason, waiting.AskedBy, waiting.HomeWalls));
        await ServiceAs(h, admin, push: push).ApproveAsync(asked.Id);

        var mine = await ServiceAs(h, sam).MineAsync();
        Assert.Equal((4, 5, true, WallRequestStatus.Approved), (mine.HomeWalls, mine.Allowed, mine.MayAdd, mine.Request!.Status));
        await push.Received(1).NotifyWallRequestAnsweredAsync(sam.Id, true);
        await HomeWallLimitTests.Walls(h, sam).CreateWallAsync("Fifth", null);
        await Assert.ThrowsAsync<UserFacingException>(() => HomeWallLimitTests.Walls(h, sam).CreateWallAsync("Sixth", null));
        await Assert.ThrowsAsync<UserFacingException>(() => ServiceAs(h, admin).ApproveAsync(asked.Id));
    }

    [Fact]
    public async Task ANo_SaysWhy_AndAllowsNothing()
    {
        using var h = new WallTestHarness();
        var (sam, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        await AddWallsAsync(h, sam, 2);
        var asked = await ServiceAs(h, sam).AskAsync("Please.");
        Assert.Equal(WallAllowanceService.OpenMessage, (await Assert.ThrowsAsync<UserFacingException>(() => ServiceAs(h, sam).AskAsync("Again."))).Message);
        await Assert.ThrowsAsync<UserFacingException>(() => ServiceAs(h, admin).DeclineAsync(asked.Id, " "));

        await ServiceAs(h, admin).DeclineAsync(asked.Id, "Not now.");

        var mine = await ServiceAs(h, sam).MineAsync();
        Assert.Equal((2, false, WallRequestStatus.Declined, "Not now."), (mine.Allowed, mine.MayAdd, mine.Request!.Status, mine.Request.Answer));
    }

    [Fact]
    public async Task WithRoomLeft_OrNoReason_NothingIsAsked()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");

        Assert.Equal(WallAllowanceService.RoomMessage, (await Assert.ThrowsAsync<UserFacingException>(() => ServiceAs(h, sam).AskAsync("More."))).Message);
        Assert.Equal(WallAllowanceService.ReasonMessage, (await Assert.ThrowsAsync<UserFacingException>(() => ServiceAs(h, sam).AskAsync(" "))).Message);
        Assert.Null((await ServiceAs(h, await GymKit.AccountAsync(h, "admin", appAdmin: true)).MineAsync()).Allowed);
    }

    [Fact]
    public async Task OnlyAnAppAdmin_ReadsAndDecides_AndATabletOrAVisitDoesNothing()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        await AddWallsAsync(h, sam, 2);
        var asked = await ServiceAs(h, sam).AskAsync("Please.");
        foreach (var who in new[] { sam, kim })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, who).WaitingAsync());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, who).CountWaitingAsync());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, who).ApproveAsync(asked.Id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, who).DeclineAsync(asked.Id, "No."));
        }

        Assert.Null((await ServiceAs(h, kim).MineAsync()).Request);
        var tablet = Substitute.For<IKioskContext>();
        tablet.IsKiosk.Returns(true);
        var visit = Substitute.For<IKioskContext>();
        visit.VisitorWallId.Returns(Guid.NewGuid());
        await Assert.ThrowsAsync<KioskRestrictedException>(() => ServiceAs(h, sam, kiosk: tablet).MineAsync());
        await Assert.ThrowsAsync<KioskRestrictedException>(() => ServiceAs(h, sam, kiosk: tablet).AskAsync("Please."));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, sam, kiosk: visit).MineAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, sam, kiosk: visit).AskAsync("Please."));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => GymKit.ServiceAs(h, sam, kiosk: tablet).CreateAsync(GymKit.Draft));
    }

    [Fact]
    public async Task AWallLeavesItsGym_ByItsOwnerOnlyWithRoom_ByAGymAdminAlways()
    {
        using var h = new WallTestHarness();
        var (gymId, gymOwner) = await GymKit.GymAsync(h);
        var sam = await GymKit.AccountAsync(h, "sam");
        var admin = await GymKit.AccountAsync(h, "admin", appAdmin: true);
        await AddWallsAsync(h, sam, 2);
        var inGym = new Wall { Name = "In the gym", OwnerId = sam.Id, GymId = gymId };
        var admins = new Wall { Name = "The admin's", OwnerId = admin.Id, GymId = gymId };
        var another = new Wall { Name = "Put out", OwnerId = sam.Id, GymId = gymId };
        await using (var db = h.CreateContext())
        {
            db.Walls.AddRange(inGym, admins, another);
            await db.SaveChangesAsync();
        }

        await AddWallsAsync(h, admin, 2);
        var refused = await Assert.ThrowsAsync<UserFacingException>(() => GymWallOutTests.ServiceAs(h, sam).TakeOutAsync(inGym.Id));
        Assert.Equal(GymWallService.NoRoomMessage, refused.Message);
        await GymWallOutTests.ServiceAs(h, gymOwner).TakeOutAsync(admins.Id);
        await GymWallOutTests.ServiceAs(h, gymOwner).TakeOutAsync(another.Id);
        Assert.Equal(3, (await ServiceAs(h, sam).MineAsync()).HomeWalls);

        var asked = await ServiceAs(h, sam).AskAsync("Out of the gym.");
        await ServiceAs(h, admin).ApproveAsync(asked.Id);
        await GymWallOutTests.ServiceAs(h, sam).TakeOutAsync(inGym.Id);
        Assert.Equal(4, (await ServiceAs(h, sam).MineAsync()).HomeWalls);
    }

    [Fact]
    public async Task TheAppRoutes_ReadTheAllowance_AndAsk()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var routes = new DeviceWallAllowanceController(ServiceAs(h, sam));

        var early = Assert.IsType<ObjectResult>(await routes.Ask(new DeviceWallRequestBody { Reason = "More." }));
        Assert.Equal(400, early.StatusCode);
        await AddWallsAsync(h, sam, 2);
        var made = Assert.IsType<ObjectResult>(await routes.Ask(new DeviceWallRequestBody { Reason = "More." }));
        Assert.Equal((201, "Pending"), (made.StatusCode, Assert.IsType<DeviceWallRequest>(made.Value).Status));

        var mine = Assert.IsType<DeviceWallAllowance>(Assert.IsType<OkObjectResult>(await routes.Mine(default)).Value);
        Assert.Equal((2, 2, false, "More."), (mine.HomeWalls, mine.Allowed, mine.MayAdd, mine.Request!.Reason));
    }

    internal static WallAllowanceService ServiceAs(
        WallTestHarness h, User who, IPushNotificationService? push = null, IKioskContext? kiosk = null, int cap = 2)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new WallAllowanceService(
            h.DbContextFactory, current, new WallCreationOptions { MaxOwnedPerUser = cap }, NullLogger<WallAllowanceService>.Instance, push, kiosk);
    }

    private static async Task AddWallsAsync(WallTestHarness h, User owner, int count)
    {
        await using var db = h.CreateContext();
        db.Walls.AddRange(Enumerable.Range(0, count).Select(i => new Wall { Name = $"Wall {i}", OwnerId = owner.Id }));
        await db.SaveChangesAsync();
    }
}
