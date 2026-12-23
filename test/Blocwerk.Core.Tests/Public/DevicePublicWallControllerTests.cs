// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// <c>/api/v1/walls/{w}/public</c> for the companion app: the owner reads and changes the setting, an admin who is not the
/// owner gets 403, an outsider 404, and with the instance switch off the route is a 404 for everybody. Who may call at
/// all is <see cref="DeviceApiRoutePostureTests"/>.
/// </summary>
public sealed class DevicePublicWallControllerTests
{
    private static readonly SetPublicWallRequest GoPublic = new()
    {
        MakePublic = true, VisitorsSeeTheWall = true, PhotosLookedOver = true, SettersAgreed = true,
    };

    [Fact]
    public async Task TheOwner_GoesPublicWithTheWholeChecklist_AndPrivateAgain()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var controller = Controller(h);

        Assert.Equal(new PublicWallResponse(true, false), Body(await controller.Get(h.WallId, default)));
        Assert.Equal(new PublicWallResponse(true, true), Body(await controller.Put(h.WallId, GoPublic, default)));
        Assert.Equal(new PublicWallResponse(true, true), Body(await controller.Get(h.WallId, default)));
        Assert.Equal(new PublicWallResponse(true, false), Body(await controller.Put(h.WallId, new SetPublicWallRequest { MakePublic = false }, default)));
    }

    [Fact]
    public async Task GoingPublic_WithoutTheWholeChecklist_OrWithoutAValue_Is400()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var controller = Controller(h);

        Refused(await controller.Put(h.WallId, new SetPublicWallRequest { MakePublic = true, VisitorsSeeTheWall = true, PhotosLookedOver = true }, default), 400);
        Refused(await controller.Put(h.WallId, new SetPublicWallRequest(), default), 400);

        Assert.Equal(new PublicWallResponse(true, false), Body(await controller.Get(h.WallId, default)));
    }

    [Fact]
    public async Task AnAdminWhoIsNotTheOwner_Gets403_AndReadsTheSettingAsNotAvailable_AnOutsiderGets404()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        h.ActingUser = await h.AddMemberAsync("admin@test", WallRole.Admin);
        var controller = Controller(h);

        Refused(await controller.Put(h.WallId, GoPublic, default), 403);
        Refused(await controller.Put(h.WallId, new SetPublicWallRequest { MakePublic = false }, default), 403);
        Assert.Equal(new PublicWallResponse(false, false), Body(await controller.Get(h.WallId, default)));

        h.ActingUser = await OutsiderAsync(h);
        Assert.IsType<NotFoundResult>(await Controller(h).Get(h.WallId, default));
        Assert.IsType<NotFoundResult>(await Controller(h).Put(h.WallId, GoPublic, default));
    }

    [Fact]
    public async Task WithTheSwitchOff_BothRoutesAre404_ForTheOwnerToo()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var controller = Controller(h, PublicWallsSwitch.Off);

        Assert.IsType<NotFoundResult>(await controller.Get(h.WallId, default));
        Assert.IsType<NotFoundResult>(await controller.Put(h.WallId, GoPublic, default));
        Assert.Equal(new PublicWallResponse(true, false), Body(await Controller(h).Get(h.WallId, default)));
    }

    [Fact]
    public async Task WithTheSwitchOff_TheOwner_CanStillMakeAFlaggedWallPrivate()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        Body(await Controller(h).Put(h.WallId, GoPublic, default));

        var off = Controller(h, PublicWallsSwitch.Off);
        Assert.Equal(new PublicWallResponse(true, true, SwitchedOn: false), Body(await off.Get(h.WallId, default)));
        h.ActingUser = await h.AddMemberAsync("admin@test", WallRole.Admin);
        Assert.IsType<NotFoundResult>(await Controller(h, PublicWallsSwitch.Off).Get(h.WallId, default));
        h.ActingUser = h.Owner;

        var after = Body(await off.Put(h.WallId, new SetPublicWallRequest { MakePublic = false }, default));

        Assert.Equal(new PublicWallResponse(false, false, SwitchedOn: false), after);
        Assert.IsType<NotFoundResult>(await off.Get(h.WallId, default));
        Assert.Equal(new PublicWallResponse(true, false), Body(await Controller(h).Get(h.WallId, default)));
    }

    [Fact]
    public async Task TheOwner_ShowsVisitorsTheLeaderboard_AndHidesItAgain()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var controller = Controller(h);
        var show = new ShowLeaderboardRequest { Shown = true };
        Refused(await controller.PutLeaderboard(h.WallId, show, default), 400); // the wall is private
        Refused(await controller.PutLeaderboard(h.WallId, new ShowLeaderboardRequest(), default), 400);
        Body(await controller.Put(h.WallId, GoPublic, default));

        Assert.Equal(new PublicWallResponse(true, true, LeaderboardShown: true), Body(await controller.PutLeaderboard(h.WallId, show, default)));
        Assert.True(Body(await controller.Get(h.WallId, default)).LeaderboardShown);
        var hide = new ShowLeaderboardRequest { Shown = false };
        var off = Controller(h, PublicWallsSwitch.Off);
        Assert.IsType<NotFoundResult>(await off.PutLeaderboard(h.WallId, show, default));
        Assert.Equal(new PublicWallResponse(true, true, SwitchedOn: false), Body(await off.PutLeaderboard(h.WallId, hide, default)));
        Body(await controller.PutLeaderboard(h.WallId, show, default));
        Assert.False(Body(await controller.PutLeaderboard(h.WallId, hide, default)).LeaderboardShown);

        h.ActingUser = await h.AddMemberAsync("admin@test", WallRole.Admin);
        Refused(await Controller(h).PutLeaderboard(h.WallId, show, default), 403);
        h.ActingUser = await OutsiderAsync(h);
        Assert.IsType<NotFoundResult>(await Controller(h).PutLeaderboard(h.WallId, show, default));
    }

    private static PublicWallResponse Body(IActionResult result) =>
        Assert.IsType<PublicWallResponse>(Assert.IsType<OkObjectResult>(result).Value);

    private static void Refused(IActionResult result, int status)
    {
        var refusal = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(status, refusal.StatusCode);
        Assert.False(string.IsNullOrEmpty(Assert.IsType<ApiErrorResponse>(refusal.Value).Message));
    }

    private static async Task<User> OutsiderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = "outsider@test", DisplayName = "Outsider" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static DevicePublicWallController Controller(WallTestHarness h, PublicWallsSwitch? publicWalls = null)
    {
        var gate = publicWalls ?? PublicWallsSwitch.On;
        var service = new PublicWallService(
            h.DbContextFactory, h.CurrentUser, gate, new DataDocumentStore(), NullLogger<PublicWallService>.Instance);
        return new DevicePublicWallController(h.DbContextFactory, h.CurrentUser, service, gate)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
    }
}
