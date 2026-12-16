// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// When the sweep wakes the installation's scan computer: one wake for all waiting scan jobs, only when no runner that may
/// take them is online and the computer was seen lately; the hook's tries, its timeout, and a wake that no runner answers.
/// </summary>
public class RunnerWakeTests
{
    [Fact]
    public async Task ManyWaitingScanJobs_MakeOneWake_ForTheInstallation()
    {
        using var rig = await WakeRig.CreateAsync();
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var jobs = new List<GpuJob>();
        for (var i = 0; i < 3; i++)
        {
            jobs.Add(await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId));
        }

        await rig.SweepAsync();
        await rig.SweepAfterAsync(TimeSpan.FromSeconds(15));

        var (body, authorization) = Assert.Single(rig.Hook.Calls);
        Assert.Equal("Bearer test-token", authorization);
        Assert.Equal(
            ("wake", "https://blocwerk.test", "process-scan", 3),
            ((string?)body["action"], (string?)body["instance"], (string?)body["reason"], (int?)body["jobs"]));
        Assert.True(Guid.TryParse((string?)body["requestId"], out _));
        foreach (var job in jobs)
        {
            Assert.Equal("Starting the scan computer…", await rig.StageAsync(job));
        }

        await rig.SweepAfterAsync(TimeSpan.FromMinutes(2));
        Assert.Equal("Starting the scan computer (for 2 minutes)…", await rig.StageAsync(jobs[0]));
        Assert.Single(rig.Hook.Calls);
    }

    [Theory]
    [InlineData("installation")]
    [InlineData("own")]
    public async Task NoWake_WhenARunnerThatMayTakeTheScanIsOnline(string online)
    {
        using var rig = await WakeRig.CreateAsync();
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        if (online == "installation")
        {
            await rig.SeenNowAsync();
        }
        else
        {
            var (own, _) = await rig.Fixture.AddRunnerAsync("own", walls: rig.Harness.WallId);
            await ScanJobSeed.CanProcessScansAsync(rig.Harness, own);
        }

        await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();

        Assert.Empty(rig.Hook.Calls);
    }

    [Fact]
    public async Task NoWake_WhenTheScanComputerWasNotSeenWithin30Days()
    {
        using var rig = await WakeRig.CreateAsync();
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(40));
        var job = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);

        await rig.SweepAsync();

        Assert.Empty(rig.Hook.Calls);
        Assert.Equal(ScanRunnerAvailability.NoRunnerText, await rig.StageAsync(job));
    }

    [Fact]
    public async Task AHookThatFails_IsTriedThreeTimes_At0And30SecondsAnd2Minutes_ThenCoolsDown_WithOnePush()
    {
        using var rig = await WakeRig.CreateAsync();
        rig.Hook.Status = HttpStatusCode.ServiceUnavailable;
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var job = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);

        await rig.SweepAsync();
        await rig.SweepAfterAsync(TimeSpan.FromSeconds(29));
        Assert.Single(rig.Hook.Calls);
        await rig.SweepAfterAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(2, rig.Hook.Calls.Count);
        await rig.SweepAfterAsync(TimeSpan.FromSeconds(119));
        Assert.Equal(2, rig.Hook.Calls.Count);
        await rig.SweepAfterAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(3, rig.Hook.Calls.Count);

        await rig.SweepAsync();
        await rig.SweepAfterAsync(TimeSpan.FromMinutes(5));
        Assert.Equal(3, rig.Hook.Calls.Count);
        Assert.Equal(RunnerWakePhase.CoolingDown, (await rig.Waker.StatusAsync(CancellationToken.None)).Phase);
        Assert.Equal("The scan computer did not start; trying again in 25 minutes.", await rig.StageAsync(job));
        await rig.Fixture.Push.Received(1).NotifyScanWakeFailedAsync(rig.Harness.WallId, rig.Harness.Owner.Id);
    }

    [Fact]
    public async Task AHookThatRefuses_With4xx_IsNotTriedAgain()
    {
        using var rig = await WakeRig.CreateAsync();
        rig.Hook.Status = HttpStatusCode.Unauthorized;
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);

        await rig.SweepAsync();
        await rig.SweepAfterAsync(TimeSpan.FromMinutes(5));

        Assert.Single(rig.Hook.Calls);
        Assert.Equal(RunnerWakePhase.CoolingDown, (await rig.Waker.StatusAsync(CancellationToken.None)).Phase);
    }

    [Fact]
    public async Task ACallPastTheTimeout_IsAFailedTry_AndTheNextTryCanSucceed()
    {
        using var rig = await WakeRig.CreateAsync();
        rig.Hook.Hang = true;
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);

        await rig.SweepAsync();
        Assert.Single(rig.Hook.Calls);
        Assert.Equal(RunnerWakePhase.Waking, (await rig.Waker.StatusAsync(CancellationToken.None)).Phase);

        rig.Hook.Hang = false;
        await rig.SweepAfterAsync(TimeSpan.FromSeconds(30));
        await rig.SweepAfterAsync(TimeSpan.FromMinutes(3));

        Assert.Equal(2, rig.Hook.Calls.Count);
        Assert.Equal(RunnerWakePhase.Waking, (await rig.Waker.StatusAsync(CancellationToken.None)).Phase);
    }

    [Fact]
    public async Task NoRunnerCalls_WithinTheBootTime_TheWakeFails_WithTheLineAndOnePush_AndWakesAgainAfterTheCooldown()
    {
        using var rig = await WakeRig.CreateAsync();
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var job = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);

        await rig.SweepAsync();
        await rig.SweepAfterAsync(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        Assert.Equal(RunnerWakePhase.Waking, (await rig.Waker.StatusAsync(CancellationToken.None)).Phase);
        await rig.SweepAfterAsync(TimeSpan.FromSeconds(1));
        await rig.SweepAsync();
        await rig.SweepAfterAsync(TimeSpan.FromSeconds(15));

        Assert.Equal("The scan computer did not start; trying again in 30 minutes.", await rig.StageAsync(job));
        await rig.Fixture.Push.Received(1).NotifyScanWakeFailedAsync(rig.Harness.WallId, rig.Harness.Owner.Id);
        await rig.Fixture.Push.DidNotReceiveWithAnyArgs().NotifyScanWaitingAsync(default, default, default, default);
        Assert.Single(rig.Hook.Calls);

        await rig.SweepAfterAsync(TimeSpan.FromMinutes(30));
        Assert.Equal(2, rig.Hook.Of("wake").Count);
    }

    [Fact]
    public async Task WakingOff_KeepsTodaysLine_AndCallsNothing()
    {
        using var rig = await WakeRig.CreateAsync(new RunnerWakeOptions { Enabled = false, Url = WakeRig.DefaultOptions.Url });
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var job = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);

        await rig.SweepAsync();
        await rig.SweepAfterAsync(TimeSpan.FromMinutes(20));

        Assert.Empty(rig.Hook.Calls);
        Assert.Equal(ScanRunnerAvailability.NoRunnerText, await rig.StageAsync(job));
        await rig.Fixture.Push.Received(1).NotifyScanWaitingAsync(rig.Harness.WallId, rig.Harness.Owner.Id, false, 15);
    }
}
