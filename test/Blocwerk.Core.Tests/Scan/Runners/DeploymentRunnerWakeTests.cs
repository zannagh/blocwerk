// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using static Blocwerk.Core.Tests.DeploymentRunnerSupport;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// The deployment runner never stands in for the sleeping scan computer: it keeps a scan from needing a wake only on a wall it
/// serves and while it can take the scan (not paused, able), and its calls, jobs and queue neither answer a wake nor keep a
/// woken scan computer on.
/// </summary>
public class DeploymentRunnerWakeTests
{
    [Theory]
    [InlineData("opted-out", true)]
    [InlineData("able", false)]
    [InlineData("paused", true)]
    [InlineData("no-scans", true)]
    public async Task TheScanComputerIsWoken_UnlessTheDeploymentRunnerCanTakeTheScan(string deploymentState, bool wakes)
    {
        using var rig = await WakeRig.CreateAsync();
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var deployment = await OnlineAsync(rig.Fixture, deploymentState == "no-scans" ? "splat" : "splat,process-scan");
        if (deploymentState == "opted-out")
        {
            await OptOutAsync(rig.Fixture, rig.Harness.WallId);
        }

        if (deploymentState == "paused")
        {
            await PauseAsync(rig.Fixture, deployment);
        }

        var job = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await using (var db = rig.Harness.CreateContext())
        {
            var expected = wakes ? ScanRunnerState.WillWake : ScanRunnerState.Online;
            Assert.Equal(expected, (await rig.Fixture.Queue.ScanRunnerAvailabilityAsync(db, rig.Harness.WallId, false, CancellationToken.None)).State);
        }

        await rig.SweepAsync();

        Assert.Equal(wakes ? 1 : 0, rig.Hook.Of("wake").Count);
        if (wakes)
        {
            Assert.Equal("Starting the scan computer…", await rig.StageAsync(job));
        }
    }

    [Fact]
    public async Task ABusyDeploymentRunner_OnAServedWall_KeepsTheScanComputerAsleep_AndTakesTheScanNext()
    {
        using var rig = await WakeRig.CreateAsync();
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var deployment = await OnlineAsync(rig.Fixture, "splat,process-scan");
        var splat = await rig.Fixture.AddJobAsync(rig.Harness.WallId);
        Assert.Equal(splat.Id, (await rig.Fixture.Queue.TryClaimAsync(deployment, null, CancellationToken.None))?.Id);
        var scan = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);

        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(2), deployment);
        Assert.Empty(rig.Hook.Calls);

        await rig.SetJobAsync(splat, GpuJobStatus.Succeeded, deployment);
        Assert.Equal(scan.Id, (await rig.Fixture.Queue.TryClaimAsync(deployment, null, CancellationToken.None))?.Id);
        Assert.Empty(rig.Hook.Calls);
    }

    [Fact]
    public async Task TheDeploymentRunnersCalls_DoNotAnswerTheWake()
    {
        using var rig = await WakeRig.CreateAsync();
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var deployment = await OnlineAsync(rig.Fixture, "splat,process-scan");
        await OptOutAsync(rig.Fixture, rig.Harness.WallId);
        await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();

        await rig.StaysOnlineAsync(WakeRig.DefaultOptions.BootTime + TimeSpan.FromMinutes(1), deployment);

        Assert.Equal(RunnerWakePhase.CoolingDown, (await rig.Waker.StatusAsync(CancellationToken.None)).Phase);
    }

    [Fact]
    public async Task AWokenScanComputer_IsReleased_WhileTheDeploymentRunnerIsBusyAndHasJobsQueued()
    {
        using var rig = await WakeRig.CreateAsync();
        var computer = await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var deployment = await OnlineAsync(rig.Fixture, "splat,process-scan");
        await OptOutAsync(rig.Fixture, rig.Harness.WallId);
        var scan = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();
        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(1), computer, deployment);
        await rig.SetJobAsync(scan, GpuJobStatus.Succeeded, computer);

        var served = await rig.Fixture.AddWallAsync("served wall", foreign: true);
        await rig.SetJobAsync(await rig.Fixture.AddJobAsync(served), GpuJobStatus.Running, deployment);
        await rig.Fixture.AddJobAsync(served);
        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(12), computer, deployment);

        Assert.Single(rig.Hook.Of("release"));
    }
}
