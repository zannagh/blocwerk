// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// Releasing the scan computer: only a wake this server made and that brought the computer up, only once it has had
/// nothing to do for the idle time; never without a stored wake or when it was on already. Also the admin warning and the
/// up-front notice.
/// </summary>
public class RunnerWakeReleaseTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AWokenRunner_IsReleased_AfterTheIdleTime_WithNothingQueuedOrRunning()
    {
        using var rig = await WakeRig.CreateAsync();
        var runner = await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var job = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();
        await StaysOnlineAsync(rig, TimeSpan.FromMinutes(2));

        await rig.SetJobAsync(job, GpuJobStatus.Running, runner);
        await StaysOnlineAsync(rig, TimeSpan.FromMinutes(15));
        Assert.Empty(rig.Hook.Of("release"));

        await rig.SetJobAsync(job, GpuJobStatus.Succeeded);
        await StaysOnlineAsync(rig, TimeSpan.FromMinutes(9));
        Assert.Empty(rig.Hook.Of("release"));
        await StaysOnlineAsync(rig, TimeSpan.FromMinutes(2));

        var release = Assert.Single(rig.Hook.Of("release"));
        Assert.Equal((string?)rig.Hook.Of("wake")[0]["requestId"], (string?)release["requestId"]);
        await StaysOnlineAsync(rig, TimeSpan.FromMinutes(30));
        Assert.Equal(2, rig.Hook.Calls.Count);
    }

    [Fact]
    public async Task AStoredWake_IsStillReleased_AfterARestart()
    {
        using var rig = await WakeRig.CreateAsync();
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var job = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();
        await StaysOnlineAsync(rig, TimeSpan.FromMinutes(1));
        await rig.SetJobAsync(job, GpuJobStatus.Succeeded);

        // A new server process: only the stored row knows the wake.
        var hook = new RunnerWakeHook(new HttpClient(rig.Hook), WakeRig.DefaultOptions, "https://blocwerk.test", NullLogger<RunnerWakeHook>.Instance);
        var restarted = new HttpRunnerWaker(
            rig.Harness.RootContextFactory, WakeRig.DefaultOptions, hook, NullLogger<HttpRunnerWaker>.Instance, rig.Fixture.Clock);
        var idle = new RunnerWakeFacts(rig.Fixture.Clock.GetUtcNow(), 0, false);
        await restarted.SweepAsync(idle, None);
        rig.Fixture.Clock.Advance(TimeSpan.FromMinutes(10));
        await restarted.SweepAsync(idle, None);

        Assert.Single(rig.Hook.Of("release"));
    }

    [Fact]
    public async Task NoRelease_WithoutAStoredWake()
    {
        using var rig = await WakeRig.CreateAsync();
        var runner = await rig.AddInstallationRunnerAsync(TimeSpan.Zero);
        var job = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SetJobAsync(job, GpuJobStatus.Succeeded, runner);

        await StaysOnlineAsync(rig, TimeSpan.FromMinutes(30));

        Assert.Empty(rig.Hook.Calls);
    }

    [Fact]
    public async Task NoWakeAndNoRelease_WhenTheScanComputerWasOnAlready_EvenPaused()
    {
        using var rig = await WakeRig.CreateAsync();
        var runner = await rig.AddInstallationRunnerAsync(TimeSpan.Zero);
        await PauseAsync(rig, runner, true);
        var job = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await StaysOnlineAsync(rig, TimeSpan.FromMinutes(5));

        await PauseAsync(rig, runner, false);
        await rig.SetJobAsync(job, GpuJobStatus.Succeeded, runner);
        await StaysOnlineAsync(rig, TimeSpan.FromMinutes(30));

        Assert.Empty(rig.Hook.Calls);
    }

    [Fact]
    public async Task NoRelease_WhenTheComputerCameUp_BeforeTheHookTookTheWake()
    {
        using var rig = await WakeRig.CreateAsync();
        rig.Hook.Hang = true;
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var job = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();
        rig.Hook.Hang = false;

        await StaysOnlineAsync(rig, TimeSpan.FromSeconds(10));
        await rig.SetJobAsync(job, GpuJobStatus.Succeeded);
        await StaysOnlineAsync(rig, TimeSpan.FromMinutes(30));

        Assert.Equal(("wake", 1), ((string?)Assert.Single(rig.Hook.Calls).Body["action"], rig.Hook.Calls.Count));
    }

    [Fact]
    public async Task ASecondFailedWakeInARow_IsShownToSiteAdmins_UntilAWakeWorks()
    {
        using var rig = await WakeRig.CreateAsync();
        rig.Hook.Status = HttpStatusCode.BadRequest;
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);

        await rig.SweepAsync();
        Assert.Null(RunnerWakeTexts.AdminWarning(await rig.Waker.StatusAsync(None)));
        await rig.SweepAfterAsync(TimeSpan.FromMinutes(31));
        Assert.Equal(
            "The scan computer did not start the last 2 times this server tried to switch it on. Check that it can be switched on and that its runner starts.",
            RunnerWakeTexts.AdminWarning(await rig.Waker.StatusAsync(None)));

        rig.Hook.Status = HttpStatusCode.Accepted;
        await rig.SweepAfterAsync(TimeSpan.FromMinutes(31));
        await StaysOnlineAsync(rig, TimeSpan.FromMinutes(1));
        Assert.Null(RunnerWakeTexts.AdminWarning(await rig.Waker.StatusAsync(None)));
    }

    [Fact]
    public async Task TheNotice_SaysWillWake_OnlyWhenWakingIsOn_NotCoolingDown_AndTheComputerWasSeenWithin30Days()
    {
        using var rig = await WakeRig.CreateAsync();
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(40));
        Assert.Equal(ScanRunnerState.None, (await AskAsync(rig)).State);

        await rig.Fixture.MarkOnlineAsync(rig.Runner!, rig.Fixture.Clock.GetUtcNow() - TimeSpan.FromDays(2));
        var answer = await AskAsync(rig);
        Assert.Equal((ScanRunnerState.WillWake, ScanRunnerAvailability.WillWakeText), (answer.State, answer.Message));

        rig.Hook.Status = HttpStatusCode.Forbidden;
        await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();
        Assert.Equal(ScanRunnerState.None, (await AskAsync(rig)).State);

        using var off = await WakeRig.CreateAsync(new RunnerWakeOptions { Enabled = false, Url = WakeRig.DefaultOptions.Url });
        await off.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        Assert.Equal(ScanRunnerState.None, (await AskAsync(off)).State);
    }

    /// <summary>Sweeps every 15 s for <paramref name="span"/>, the installation's runner calling each time.</summary>
    private static async Task StaysOnlineAsync(WakeRig rig, TimeSpan span)
    {
        for (var at = TimeSpan.Zero; at < span; at += TimeSpan.FromSeconds(15))
        {
            rig.Fixture.Clock.Advance(TimeSpan.FromSeconds(15));
            await rig.SeenNowAsync();
            await rig.SweepAsync();
        }
    }

    private static async Task PauseAsync(WakeRig rig, GpuRunner runner, bool paused)
    {
        await using var db = rig.Harness.CreateContext();
        await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Paused, paused));
    }

    private static async Task<ScanRunnerAvailability> AskAsync(WakeRig rig)
    {
        await using var db = rig.Harness.CreateContext();
        return await rig.Fixture.Queue.ScanRunnerAvailabilityAsync(db, rig.Harness.WallId, false, None);
    }
}
