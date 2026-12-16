// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using static Blocwerk.Core.Tests.DeploymentRunnerSupport;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// The deployment runner processes scans as the installation's fallback, a peer of the site admin's shared runner: it waits
/// while the wall's own runner is idle, takes a create job only with <c>process-scan-create</c>, and stays away from a wall
/// that opted out (also for a scan it already holds).
/// </summary>
public class DeploymentRunnerScanTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData("online", false)]
    [InlineData("paused", true)]
    [InlineData("busy", true)]
    [InlineData("recognizing", true)]
    [InlineData("offline", true)]
    [InlineData("none", true)]
    public async Task TheDeploymentRunner_IsTheFallback_BehindTheWallsOwnRunner(string own, bool takes)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var ownRunner = own == "none" ? null : (await f.AddRunnerAsync("own", online: own != "offline", walls: h.WallId)).Runner;
        if (ownRunner is not null)
        {
            await ScanJobSeed.CanProcessScansAsync(h, ownRunner);
        }

        await SetStateAsync(f, ownRunner, own);
        var deployment = await OnlineAsync(f, "splat,process-scan");
        var job = await ScanJobSeed.AddAsync(f, h.WallId);

        Assert.Equal(takes ? job.Id : null, (await f.Queue.TryClaimAsync(deployment, null, None))?.Id);
        Assert.Null((await AvailabilityAsync(f, h.WallId)).Reason);
    }

    [Fact]
    public async Task ACreateJob_GoesToTheDeploymentRunner_OnlyWithProcessScanCreate()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var deployment = await OnlineAsync(f, "splat,process-scan");
        var job = await ScanJobSeed.AddAsync(f, h.WallId, create: true);

        Assert.Null(await f.Queue.TryClaimAsync(deployment, null, None));
        await ScanJobSeed.CanProcessScansAsync(h, deployment, "splat,process-scan,process-scan-create");

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(deployment, null, None))?.Id);
    }

    [Fact]
    public async Task AnOptedOutWall_GetsNoScanFromTheDeploymentRunner_AndIsToldNoRunnerIsThere()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var deployment = await OnlineAsync(f, "splat,process-scan,process-scan-create");
        await OptOutAsync(f, h.WallId);
        await ScanJobSeed.AddAsync(f, h.WallId);

        Assert.Null(await f.Queue.TryClaimAsync(deployment, null, None));
        Assert.Equal(ScanRunnerNoneReason.NoRunner, (await AvailabilityAsync(f, h.WallId)).Reason);
    }

    [Fact]
    public async Task AWallThatOptsOut_TakesBackTheScanTheDeploymentRunnerHolds()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var deployment = await OnlineAsync(f, "splat,process-scan");
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(deployment, null, None))?.Id);
        Assert.Equal(RunnerJobOutcome.Ok, (await f.Queue.ScanFileForRunnerAsync(deployment, job.Id, ScanJobSeed.Video, None)).Outcome);

        await OptOutAsync(f, h.WallId);

        Assert.NotEqual(RunnerJobOutcome.Ok, (await f.Queue.ScanFileForRunnerAsync(deployment, job.Id, ScanJobSeed.Video, None)).Outcome);
        Assert.Equal(WallCaptureStatus.ProcessingQueued, await ScanJobSeed.ScanStatusAsync(h, job.CaptureId));
    }

    private static async Task<ScanRunnerAvailability> AvailabilityAsync(RunnerFixture f, Guid wallId)
    {
        await using var db = f.Harness.CreateContext();
        return await f.Queue.ScanRunnerAvailabilityAsync(db, wallId, isCreate: false, None);
    }

    private static async Task SetStateAsync(RunnerFixture f, GpuRunner? own, string state)
    {
        if (state == "paused")
        {
            await PauseAsync(f, own!);
        }

        if (state == "recognizing")
        {
            await using var db = f.Harness.CreateContext();
            db.RecognitionJobs.Add(new RecognitionJob
            {
                Kind = "detect", WallId = f.Harness.WallId, InputSha256 = "00", Status = GpuJobStatus.Running,
                ClaimedByRunnerId = own!.Id, CreatedAt = f.Clock.GetUtcNow(),
            });
            await db.SaveChangesAsync();
        }

        if (state == "busy")
        {
            var splat = await f.AddJobAsync(f.Harness.WallId);
            Assert.Equal(splat.Id, (await f.Queue.TryClaimAsync(own!, null, None))?.Id);
        }
    }
}
