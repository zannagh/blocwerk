// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Runners;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The wall page's "3D runners" card for the companion app (<c>/api/v1/walls/{w}/runners</c>) and a runner's own settings
/// (<c>/api/v1/runners/{id}</c>): wall admins list and approve (creating is web only); members and guests get 403, other accounts 404;
/// the runner's owner revokes it and picks its walls; sharing is for installation administrators.
/// </summary>
public sealed class DeviceRunnersControllerTests
{
    [Fact]
    public async Task TheOwner_ListsTheCard()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        await f.AddRunnerAsync("gpu", walls: h.WallId);

        var card = Ok(await Wall(f).List(h.WallId, default));
        Assert.True(card.Enabled);
        Assert.True(card.CanChangeRunners);
        Assert.Equal(["gpu"], card.Runners.Select(r => r.Name));
    }

    /// <summary>
    /// A runner key outlives the device key that would mint it, so a stolen phone must not be able to make one: no route of
    /// the device API creates a runner, and no device-key route answers with a runner key.
    /// </summary>
    [Fact]
    public void NoDeviceKeyRoute_CreatesARunner()
    {
        var deviceRunnerRoutes = ApiSurfaceAuthorizationTests.AllEndpoints()
            .Where(e => e.Metadata.GetMetadata<IAuthorizeData>()?.Policy == BlocwerkPolicies.DeviceApiKey)
            .Where(e => e.RoutePattern.RawText!.Contains("runners", StringComparison.Ordinal))
            .Select(e => $"{string.Join(",", e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)} {e.RoutePattern.RawText}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(
            new[]
            {
                "DELETE api/v1/runners/{runnerId:guid}",
                "GET api/v1/runners/{runnerId:guid}/walls",
                "GET api/v1/walls/{wallId:guid}/runners",
                "PUT api/v1/runners/{runnerId:guid}/shared",
                "PUT api/v1/runners/{runnerId:guid}/walls/{wallId:guid}",
                "PUT api/v1/walls/{wallId:guid}/runners/{runnerId:guid}/approval",
            },
            deviceRunnerRoutes);
        Assert.DoesNotContain(
            typeof(DeviceWallRunnersController).Assembly.GetTypes().Where(t => t.Namespace == typeof(DeviceWallRunnersController).Namespace),
            t => t.GetProperties().Any(p => p.PropertyType == typeof(GpuRunnerCreated)));
    }

    [Fact]
    public async Task AWallAdmin_ListsTheCard()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        h.ActingUser = await h.AddMemberAsync("admin@test", WallRole.Admin);

        Assert.Empty(Ok(await Wall(f).List(h.WallId, default)).Runners);
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Moderator)]
    [InlineData(WallRole.Guest)]
    public async Task AMemberWithoutTheRole_Gets403(WallRole role)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("gpu", walls: h.WallId);
        h.ActingUser = await h.AddMemberAsync($"{role}@test", role);

        Refused((await Wall(f).List(h.WallId, default)).Result, 403);
        Refused(await Wall(f).SetApproval(h.WallId, runner.Id, new DeviceRunnerFlagRequest { Value = true }, default), 403);
        Refused(await Runner(f).Revoke(runner.Id), 403);
    }

    [Fact]
    public async Task AnotherAccount_AndAnUnknownWall_Get404()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var unknown = await Wall(f).List(Guid.NewGuid(), default);
        h.ActingUser = await OutsiderAsync(h);

        Assert.IsType<NotFoundResult>(unknown.Result);
        Assert.IsType<NotFoundResult>((await Wall(f).List(h.WallId, default)).Result);
        Assert.IsType<NotFoundResult>(await Wall(f).SetApproval(h.WallId, Guid.NewGuid(), new DeviceRunnerFlagRequest { Value = true }, default));
    }

    [Fact]
    public async Task ABodyWithoutItsField_Is400()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);

        Refused(await Wall(f).SetApproval(h.WallId, Guid.NewGuid(), new DeviceRunnerFlagRequest(), default), 400);
        Refused(await Runner(f).SetShared(Guid.NewGuid(), null), 400);
        Refused((await Runner(f).SetServesWall(Guid.NewGuid(), h.WallId, new DeviceRunnerFlagRequest())).Result, 400);
    }

    [Fact]
    public async Task AnAdmin_ApprovesAnotherAdminsSharedRunner_ForTheWall()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var other = await OutsiderAsync(h);
        var (runner, _) = await f.AddRunnerAsync("shared", shared: true, ownerId: other.Id);

        Assert.IsType<NoContentResult>(await Wall(f).SetApproval(h.WallId, runner.Id, new DeviceRunnerFlagRequest { Value = true }, default));
        Assert.True(Ok(await Wall(f).List(h.WallId, default)).Runners.Single(r => r.Id == runner.Id).ApprovedForThisWall);
        Assert.IsType<NoContentResult>(await Wall(f).SetApproval(h.WallId, runner.Id, new DeviceRunnerFlagRequest { Value = false }, default));
    }

    [Fact]
    public async Task TheRunnersOwner_PicksItsWalls_AndRevokesIt()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var second = await f.AddWallAsync("Second");
        var (runner, _) = await f.AddRunnerAsync("gpu", walls: h.WallId);

        var walls = Ok(await Runner(f).Walls(runner.Id));
        Assert.Equal([(h.WallId, true), (second, false)], walls.Select(w => (w.WallId, w.Serves)).OrderBy(w => !w.Serves));
        var after = Ok(await Runner(f).SetServesWall(runner.Id, second, new DeviceRunnerFlagRequest { Value = true }));
        Assert.All(after, w => Assert.True(w.Serves));

        Assert.IsType<NoContentResult>(await Runner(f).Revoke(runner.Id));
        Assert.Empty(Ok(await Wall(f).List(h.WallId, default)).Runners); // the card lists live runners only
    }

    [Fact]
    public async Task SharingIsForInstallationAdmins_AndAnUnknownRunnerIs404()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("gpu", walls: h.WallId);

        Refused(await Runner(f).SetShared(runner.Id, new DeviceRunnerFlagRequest { Value = true }), 403);
        Refused(await Runner(f).Revoke(Guid.NewGuid()), 404, DeviceRunnersController.NotFoundMessage);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == h.Owner.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.Role, IdentityRole.Admin));
        }

        Assert.IsType<NoContentResult>(await Runner(f).SetShared(runner.Id, new DeviceRunnerFlagRequest { Value = true }));
        Refused(await Runner(f).SetShared(Guid.NewGuid(), new DeviceRunnerFlagRequest { Value = true }), 404);
    }

    [Fact]
    public async Task AnotherAccount_CannotTouchTheOwnersRunner()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("gpu", walls: h.WallId);
        h.ActingUser = await OutsiderAsync(h);

        Refused(await Runner(f).Revoke(runner.Id), 403);
        Refused((await Runner(f).SetServesWall(runner.Id, h.WallId, new DeviceRunnerFlagRequest { Value = false })).Result, 403);
    }

    private static T Ok<T>(ActionResult<T> result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private static void Refused(IActionResult? result, int status, string? message = null)
    {
        var refused = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(refused.Value);
        if (message is not null)
        {
            Assert.Equal(message, error.Message);
        }
    }

    private static async Task<User> OutsiderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = $"outsider-{Guid.NewGuid():N}@test", DisplayName = "Outsider" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static GpuRunnerService Service(RunnerFixture f) =>
        new(f.Harness.DbContextFactory, f.Harness.CurrentUser, f.Queue, f.NewRecognitionQueue(), NullLogger<GpuRunnerService>.Instance, null);

    private static DeviceWallRunnersController Wall(RunnerFixture f) =>
        new(Service(f), f.Harness.DbContextFactory, f.Harness.CurrentUser) { ControllerContext = DeviceContext() };

    private static DeviceRunnersController Runner(RunnerFixture f) => new(Service(f)) { ControllerContext = DeviceContext() };

    private static ControllerContext DeviceContext()
    {
        var http = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() };
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("blocwerk.test");
        return new ControllerContext { HttpContext = http };
    }
}
