// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Core.Tests.ApiAnswers;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionBoulderKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A wall into a gym as it is created, and out of it again, on the companion app's routes.</summary>
public sealed class DeviceGymWallTests
{
    [Fact]
    public async Task AModerator_AddsAWallToTheGym_Once_AndOwnsIt()
    {
        using var h = new WallTestHarness();
        var moderator = await GymKit.AccountAsync(h, "moderator");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        var body = Body();

        var first = Ok<DeviceCreatedWall>(await Walls(h, moderator).CreateInGym(gymId, body, default));
        var retry = Ok<DeviceCreatedWall>(await Walls(h, moderator).CreateInGym(gymId, body, default));

        Assert.Equal(first, retry);
        await using var db = h.CreateContext();
        var wall = await db.Walls.IgnoreQueryFilters().SingleAsync();
        Assert.Equal((first.WallId, gymId, moderator.Id, "Spray", 40), (wall.Id, wall.GymId, wall.OwnerId, wall.Name, wall.Angle));

        // The same key for another gym, or for a home wall, is another write.
        Assert.Equal(400, Status(await Walls(h, moderator).CreateInGym(Guid.NewGuid(), body, default)));
        Assert.Equal(400, Status(await Walls(h, moderator).Create(body, default)));
    }

    [Fact]
    public async Task WithoutARole_APoint_OrPublicWalls_NoWallIsMade_AndTheKeyStaysFree()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h);
        var stranger = await GymKit.AccountAsync(h, "stranger");
        var body = Body();

        Refused(403, DeviceWallsController.NotYourGymMessage, await Walls(h, stranger).CreateInGym(gymId, Body(), default));
        Refused(403, DeviceWallsController.NotYourGymMessage, await Walls(h, owner).CreateInGym(Guid.NewGuid(), Body(), default));
        Refused(400, GymWallPlacement.SwitchedOff, await Walls(h, owner, PublicWallsSwitch.Off).CreateInGym(gymId, body, default));
        body.PhotosLookedOver = null;
        Assert.Equal(400, Status(await Walls(h, owner).CreateInGym(gymId, body, default)));
        await using (var db = h.CreateContext())
        {
            Assert.False(await db.Walls.IgnoreQueryFilters().AnyAsync());
        }

        body.PhotosLookedOver = true;
        Ok<DeviceCreatedWall>(await Walls(h, owner).CreateInGym(gymId, body, default));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheOwnerOrTheGymsAdmin_TakesTheWallOut(bool byOwner)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (gymId, admin) = await GymKit.GymAsync(h);
        await GymKit.PutWallIntoAsync(h, gymId);
        var routes = Way(h, byOwner ? h.Owner : admin);

        Assert.Equal(new DeviceWallGym(gymId, "Blockhaus", byOwner), Ok<DeviceWallGym>(await routes.Get(h.WallId, default)));
        Assert.IsType<NoContentResult>(await routes.TakeOut(h.WallId, default));

        Assert.IsType<NoContentResult>(await routes.Get(h.WallId, default));
        await using var db = h.CreateContext();
        Assert.Null((await db.Walls.IgnoreQueryFilters().SingleAsync()).GymId);
        Assert.IsType<NoContentResult>(await Way(h, h.Owner).TakeOut(h.WallId, default));
    }

    [Fact]
    public async Task AnybodyElse_LearnsNothing_AndTakesNothingOut()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var moderator = await GymKit.AccountAsync(h, "moderator");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        await GymKit.PutWallIntoAsync(h, gymId);

        foreach (var who in new[] { moderator, await h.AddMemberAsync("member@test", WallRole.Admin), await GymKit.AccountAsync(h, "stranger") })
        {
            foreach (var wallId in new[] { h.WallId, Guid.NewGuid() })
            {
                Assert.IsType<NoContentResult>(await Way(h, who).Get(wallId, default));
                Refused(403, GymWallService.NotAllowed, await Way(h, who).TakeOut(wallId, default));
            }
        }

        await using var db = h.CreateContext();
        Assert.Equal(gymId, (await db.Walls.IgnoreQueryFilters().SingleAsync()).GymId);
    }

    [Fact]
    public async Task OverHttp_EveryRoute_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (gymId, owner) = await GymKit.GymAsync(h);
        await GymKit.PutWallIntoAsync(h, gymId);
        using var limiter = new DeviceKeyWallCreateRateLimiter();

        // The new wall is the gym owner's; the receipt is kept for the phone's account.
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton<IWallService>(ServiceAs(h, owner, PublicWallsSwitch.On))
            .AddSingleton(new DeviceWriteReceiptService(h.DbContextFactory))
            .AddSingleton(limiter)
            .AddSingleton<IGymWallService>(GymWallOutTests.ServiceAs(h, h.Owner)));

        await host.AnswersAsDescribedAsync(
            "POST",
            $"/api/v1/gyms/{gymId}/walls",
            $$"""{"clientRequestId":"{{Guid.NewGuid()}}","name":"Spray","angle":40,"visitorsSeeTheWall":true,"photosLookedOver":true,"settersAgreed":true}""");
        await host.AnswersAsDescribedAsync("GET", $"/api/v1/walls/{h.WallId}/gym");
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/walls/{h.WallId}/gym");
        await host.AnswersAsDescribedAsync("GET", $"/api/v1/walls/{h.WallId}/gym");
    }

    private static DeviceCreateGymWallRequest Body() => new()
    {
        ClientRequestId = Guid.NewGuid(), Name = " Spray ", Angle = 40, VisitorsSeeTheWall = true, PhotosLookedOver = true, SettersAgreed = true,
    };

    private static WallService ServiceAs(WallTestHarness h, User who, PublicWallsSwitch publicWalls) => new(
        h.DbContextFactory, CurrentAs(who), h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance, publicWalls: publicWalls);

    private static ICurrentUserService CurrentAs(User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return current;
    }

    private static DeviceWallsController Walls(WallTestHarness h, User who, PublicWallsSwitch? publicWalls = null) => new(
        h.DbContextFactory, CurrentAs(who), ServiceAs(h, who, publicWalls ?? PublicWallsSwitch.On),
        new DeviceWriteReceiptService(h.DbContextFactory), new DeviceKeyWallCreateRateLimiter())
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
    };

    private static DeviceWallGymController Way(WallTestHarness h, User who) => new(GymWallOutTests.ServiceAs(h, who));

    private static void Refused(int status, string message, IActionResult result) =>
        Assert.Equal((status, message), (Status(result), Assert.IsType<ApiErrorResponse>(((ObjectResult)result).Value).Message));
}
