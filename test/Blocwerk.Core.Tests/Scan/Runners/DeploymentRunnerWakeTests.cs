// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using static Blocwerk.Core.Tests.DeploymentRunnerSupport;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// The deployment runner is an installation runner for waking: a scan wakes it, and a queued splat job of any wall that did
/// not opt out keeps it from being released, as it would take that job.
/// </summary>
public class DeploymentRunnerWakeTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task AQueuedSplatJob_KeepsTheWokenDeploymentRunnerOn_UnlessItsWallOptedOut(bool optedOut, bool released)
    {
        using var rig = await WakeRig.CreateAsync();
        var deployment = await OnlineAsync(rig.Fixture, "splat,process-scan", ago: TimeSpan.FromDays(2));
        var scan = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();
        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(1), deployment);
        Assert.Single(rig.Hook.Of("wake"));

        var other = await rig.Fixture.AddWallAsync("other wall", foreign: true);
        if (optedOut)
        {
            await OptOutAsync(rig.Fixture, other);
        }

        await rig.SetJobAsync(scan, GpuJobStatus.Succeeded);
        await rig.Fixture.AddJobAsync(other);
        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(12), deployment);

        Assert.Equal(released ? 1 : 0, rig.Hook.Of("release").Count);
    }
}
