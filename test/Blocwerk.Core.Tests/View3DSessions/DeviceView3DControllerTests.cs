// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.View3DSessions;

/// <summary>
/// <c>/api/v1/walls/{w}/view3d</c> and its session: each status, members only (404 otherwise), 409 when the view does
/// not open, 404 for a boulder of another wall, and an absolute URL on the instance's origin carrying the token.
/// </summary>
public sealed class DeviceView3DControllerTests
{
    [Fact]
    public async Task TheStatus_FollowsThe3DPage()
    {
        using var harness = new WallTestHarness();
        await View3DSessionFixture.CreateAsync(harness);
        Assert.Equal("Ok", await StatusAsync(harness));

        await SetMaintenanceAsync(harness, Guid.NewGuid());
        Assert.Equal("UnderMaintenance", await StatusAsync(harness));

        await SetMaintenanceAsync(harness, harness.Owner.Id);
        Assert.Equal("Ok", await StatusAsync(harness));

        await using (var db = harness.CreateContext())
        {
            // One active model per wall: retire the good one first, then activate the old one that does not parse.
            await db.WallGeometryModels.Where(m => m.IsActive).ExecuteUpdateAsync(s => s.SetProperty(m => m.IsActive, false));
            await db.WallGeometryModels.Where(m => m.Source == "old").ExecuteUpdateAsync(s => s.SetProperty(m => m.IsActive, true));
        }

        Assert.Equal("InvalidGeometry", await StatusAsync(harness));
    }

    [Fact]
    public async Task AWallWithoutAModel_HasNoGeometry_AndMakesNoSession()
    {
        using var harness = new WallTestHarness();
        await View3DSessionFixture.CreateAsync(harness, withGeometry: false);

        Assert.Equal("NoGeometry", await StatusAsync(harness));
        var refused = await Controller(harness).Session(harness.WallId, new View3DSessionRequest(null), CancellationToken.None);
        Assert.Equal(DeviceView3DController.NotOpenMessage, Assert.IsType<ApiErrorResponse>(Assert.IsType<ConflictObjectResult>(refused).Value).Message);
    }

    [Fact]
    public async Task ANonMember_GetsNotFound_ForBothRoutes()
    {
        using var harness = new WallTestHarness();
        await View3DSessionFixture.CreateAsync(harness);
        harness.ActingUser = new User { Identifier = "stranger@test", DisplayName = "Stranger" };
        var controller = Controller(harness);

        Assert.IsType<NotFoundResult>(await controller.Status(harness.WallId, CancellationToken.None));
        Assert.IsType<NotFoundResult>(await controller.Session(harness.WallId, new View3DSessionRequest(null), CancellationToken.None));
    }

    [Fact]
    public async Task ASession_IsAnAbsoluteUrlToThe3DPage_WithItsBoulderAndAToken()
    {
        using var harness = new WallTestHarness();
        await View3DSessionFixture.CreateAsync(harness);
        var boulder = await VisitFixture.SeedBoulderAsync(harness, harness.WallId);

        var result = await Controller(harness).Session(harness.WallId, new View3DSessionRequest(boulder), CancellationToken.None);

        var body = Assert.IsType<View3DSessionResponse>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.StartsWith($"https://blocwerk.example/walls/{harness.WallId}/3d?boulder={boulder}&vt=", body.Url);
        Assert.True(body.ExpiresAt <= DateTimeOffset.UtcNow.AddSeconds(61));
        Assert.DoesNotContain("bwk_", body.Url);
    }

    [Fact]
    public async Task ABoulderOfAnotherWall_IsNotFound()
    {
        using var harness = new WallTestHarness();
        await View3DSessionFixture.CreateAsync(harness);
        var foreign = await VisitFixture.SeedBoulderAsync(harness, await VisitFixture.SeedOtherWallAsync(harness));

        var result = await Controller(harness).Session(harness.WallId, new View3DSessionRequest(foreign), CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    private static async Task<string> StatusAsync(WallTestHarness harness)
    {
        var ok = Assert.IsType<OkObjectResult>(await Controller(harness).Status(harness.WallId, CancellationToken.None));
        return Assert.IsType<View3DStatusResponse>(ok.Value).Status;
    }

    private static async Task SetMaintenanceAsync(WallTestHarness harness, Guid by)
    {
        await using var db = harness.CreateContext();
        await db.Walls.Where(w => w.Id == harness.WallId)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.UnderMaintenance, true).SetProperty(w => w.MaintenanceByUserId, (Guid?)by));
    }

    private static DeviceView3DController Controller(WallTestHarness harness)
    {
        var f = new Blocwerk.Core.Visits.View3DSessionStore(
            harness.DbContextFactory, Microsoft.Extensions.Logging.Abstractions.NullLogger<Blocwerk.Core.Visits.View3DSessionStore>.Instance);
        var settings = new BlocwerkSettings();
        settings.Server.Url = "https://blocwerk.example";
        var http = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() };
        return new DeviceView3DController(
            Wall3DViewAccessTests.NewService(harness),
            f,
            new Blocwerk.Authentication.View3D.View3DSessionToken(View3DSessionFixture.Protection),
            harness.DbContextFactory,
            harness.CurrentUser,
            settings)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
    }
}
