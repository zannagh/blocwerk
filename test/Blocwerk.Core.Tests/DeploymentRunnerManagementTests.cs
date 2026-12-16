// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.DeploymentRunnerSupport;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The deployment runner is managed by configuration only: the runners UI and the device API cannot revoke, share or approve
/// it (even for a site admin), do not list it, and it does not count toward a user's runners.
/// </summary>
public class DeploymentRunnerManagementTests
{
    [Fact]
    public async Task Service_CannotRevokeShareOrApproveIt_EvenForASiteAdmin()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var id = (await RegisterAsync(f, Enabled()))!.Id;
        await GpuRunnerServiceTests.MakeSiteAdminAsync(h, h.Owner);
        await OfferAsync(h, id); // even when its row says shared, approval stays out of reach

        await Assert.ThrowsAsync<UserFacingException>(() => Service(f).RevokeAsync(id));
        await Assert.ThrowsAsync<UserFacingException>(() => Service(f).SetSharedAsync(id, false));
        await Assert.ThrowsAsync<UserFacingException>(() => Service(f).SetRunnerApprovalAsync(h.WallId, id, true));

        await AssertUntouchedAsync(f, id);
    }

    [Fact]
    public async Task Api_CannotRevokeShareOrApproveIt()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var id = (await RegisterAsync(f, Enabled()))!.Id;
        await GpuRunnerServiceTests.MakeSiteAdminAsync(h, h.Owner);
        await OfferAsync(h, id);
        var flag = new DeviceRunnerFlagRequest { Value = true };

        AssertStatus(await Runner(f).Revoke(id), StatusCodes.Status404NotFound);
        AssertStatus(await Runner(f).SetShared(id, flag), StatusCodes.Status404NotFound);
        AssertStatus(await Wall(f).SetApproval(h.WallId, id, flag, default), StatusCodes.Status400BadRequest);

        await AssertUntouchedAsync(f, id);
    }

    [Fact]
    public async Task ItIsNotListed_AndNotCountedTowardAUsersRunners()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h, new GpuRunnerOptions { ClaimWait = TimeSpan.Zero, MaxRunnersPerUser = 1 });
        await RegisterAsync(f, Enabled());
        await GpuRunnerServiceTests.MakeSiteAdminAsync(h, h.Owner);

        var created = await Service(f).CreateAsync(h.WallId, "mine");

        Assert.Equal([created.Runner.Id], (await Service(f).ListForWallAsync(h.WallId)).Select(r => r.Id));
        Assert.Equal([created.Runner.Id], (await Service(f).ListAllAsync()).Select(r => r.Id));
    }

    private static async Task OfferAsync(WallTestHarness h, Guid runnerId)
    {
        await using var db = h.CreateContext();
        await db.GpuRunners.Where(r => r.Id == runnerId).ExecuteUpdateAsync(s => s.SetProperty(r => r.SharedWithOtherWalls, true));
    }

    private static async Task AssertUntouchedAsync(RunnerFixture f, Guid id)
    {
        var row = (await RowAsync(f, RunnerScope.Deployment))!;
        Assert.Equal(id, row.Id);
        Assert.Null(row.RevokedAt);
        Assert.True(row.SharedWithOtherWalls);
        Assert.Equal(id, (await f.Queue.AuthenticateAsync(Key, CancellationToken.None))?.Id);
        await using var db = f.Harness.CreateContext();
        Assert.False(await db.GpuRunnerApprovals.AnyAsync(a => a.RunnerId == id));
    }

    private static void AssertStatus(IActionResult result, int status) =>
        Assert.Equal(status, Assert.IsAssignableFrom<ObjectResult>(result).StatusCode);

    private static GpuRunnerService Service(RunnerFixture f) =>
        new(f.Harness.DbContextFactory, f.Harness.CurrentUser, f.Queue, f.NewRecognitionQueue(), NullLogger<GpuRunnerService>.Instance, null);

    private static DeviceWallRunnersController Wall(RunnerFixture f) =>
        new(Service(f), f.Harness.DbContextFactory, f.Harness.CurrentUser) { ControllerContext = DeviceContext() };

    private static DeviceRunnersController Runner(RunnerFixture f) => new(Service(f)) { ControllerContext = DeviceContext() };

    private static ControllerContext DeviceContext() =>
        new() { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } };
}
