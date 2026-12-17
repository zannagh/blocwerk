// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Jobs;
using Blocwerk.Core.Recognition;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>GET /api/v1/walls/{w}/progress</c> for the companion app: the wall's admins read its job progress, a member without the
/// role is refused, a stranger sees a missing wall, a kiosk is refused. Who may call at all is
/// <see cref="DeviceApiRoutePostureTests"/>.
/// </summary>
public sealed class DeviceWallProgressControllerTests
{
    [Fact]
    public async Task AnAdmin_ReadsTheWallsBatch_AMemberIsRefused_AStrangerSeesNoWall()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await AddJobsAsync(h);

        var snapshot = Assert.IsType<JobProgressSnapshot>(Assert.IsType<OkObjectResult>(await Controller(h).Get(h.WallId, default)).Value);
        var job = Assert.Single(snapshot.Jobs);
        Assert.Equal((JobKinds.HoldDetection, 1, 2), (job.Kind, job.Step, job.TotalSteps));

        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(await Controller(h).Get(h.WallId, default)).StatusCode);

        h.ActingUser = await h.AddMemberAsync("admin@test", WallRole.Admin);
        Assert.Single(Assert.IsType<JobProgressSnapshot>(Assert.IsType<OkObjectResult>(await Controller(h).Get(h.WallId, default)).Value).Jobs);

        Assert.IsType<NotFoundResult>(await Controller(h).Get(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task AKiosk_IsRefused()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await AddJobsAsync(h);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(h.WallId);

        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(await Controller(h, kiosk).Get(h.WallId, default)).StatusCode);
    }

    private static async Task AddJobsAsync(WallTestHarness h)
    {
        var created = DateTimeOffset.UtcNow.AddSeconds(-30);
        await using var db = h.CreateContext();
        db.RecognitionJobs.Add(new RecognitionJob
        {
            Kind = RecognitionKinds.DetectHolds, WallId = h.WallId, Status = GpuJobStatus.Succeeded, InputSha256 = "x", CreatedAt = created, CompletedAt = created.AddSeconds(5),
            CallerKey = "photo:a",
        });
        db.RecognitionJobs.Add(new RecognitionJob
        {
            Kind = RecognitionKinds.DetectHolds, WallId = h.WallId, Status = GpuJobStatus.Queued, InputSha256 = "x", CreatedAt = created, CallerKey = "photo:b",
        });
        await db.SaveChangesAsync();
    }

    private static DeviceWallProgressController Controller(WallTestHarness h, IKioskContext? kiosk = null) =>
        new(h.DbContextFactory, h.CurrentUser, new JobProgressService(h.DbContextFactory, h.CurrentUser, new JobProgressReader(h.RootContextFactory), kiosk))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
}
