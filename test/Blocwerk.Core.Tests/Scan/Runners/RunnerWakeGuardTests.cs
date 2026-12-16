// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Runners;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// The guards around a wake: a release retry is dropped once the computer has work again; a runner that cannot take the
/// waiting job neither stops nor answers a wake the right way; every job an installation runner may take or holds keeps
/// it on; only scans that waited through a failed wake are told; a retried wake keeps its reason across a restart.
/// </summary>
public class RunnerWakeGuardTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AReleaseRetry_IsDropped_WhenTheComputerGetsWorkBeforeIt()
    {
        using var rig = await WakeRig.CreateAsync();
        var runner = await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var job = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();
        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(1));
        await rig.SetJobAsync(job, GpuJobStatus.Succeeded);
        rig.Hook.Status = HttpStatusCode.ServiceUnavailable;
        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(15));
        Assert.Single(rig.Hook.Of("release"));

        rig.Hook.Status = HttpStatusCode.Accepted;
        var next = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SetJobAsync(next, GpuJobStatus.Running, runner);
        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(5));
        Assert.Single(rig.Hook.Of("release"));

        await rig.SetJobAsync(next, GpuJobStatus.Succeeded);
        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(11));
        Assert.Equal(2, rig.Hook.Of("release").Count);
    }

    [Fact]
    public async Task ACreateScan_WithOnlyANonCreateRunnerOnline_DoesNotWake_AndThatRunnerNeverAnswersAWake()
    {
        using var rig = await WakeRig.CreateAsync();
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        await ScanJobSeed.CanProcessScansAsync(rig.Harness, rig.Runner!, "splat,process-scan,process-scan-create");
        var admin = await ScanRunnerSet.UserAsync(rig.Harness, "second-admin", IdentityRole.Admin);
        var (updater, _) = await rig.Fixture.AddRunnerAsync("updates only", shared: true, ownerId: admin.Id);
        await ScanJobSeed.CanProcessScansAsync(rig.Harness, updater);
        await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId, create: true);

        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(2), updater);
        Assert.Empty(rig.Hook.Calls);

        // The runner that only updates goes quiet: the wake goes out; it calls again, but cannot take the job, so it does not answer.
        await rig.SweepAfterAsync(TimeSpan.FromMinutes(2));
        Assert.Single(rig.Hook.Of("wake"));
        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(11), updater);

        var status = await rig.Waker.StatusAsync(None);
        Assert.Equal((RunnerWakePhase.CoolingDown, 1), (status.Phase, status.Failures));
        Assert.Single(rig.Hook.Calls);
    }

    [Fact]
    public async Task AnySplatOrRecognitionJobTheComputerMayTakeOrHolds_KeepsItFromBeingReleased()
    {
        using var rig = await WakeRig.CreateAsync();
        var runner = await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var scan = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();
        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(1));
        await rig.SetJobAsync(scan, GpuJobStatus.Succeeded);

        await rig.Fixture.ApproveAsync(rig.Harness.WallId, runner);
        var splat = await rig.Fixture.AddJobAsync(rig.Harness.WallId);
        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(15));
        Assert.Empty(rig.Hook.Of("release"));

        await rig.SetJobAsync(splat, GpuJobStatus.Succeeded);
        await using (var db = rig.Harness.CreateContext())
        {
            db.RecognitionJobs.Add(new RecognitionJob
            {
                Kind = "markers", WallId = rig.Harness.WallId, InputSha256 = "x", Status = GpuJobStatus.Running, ClaimedByRunnerId = runner.Id,
                LeaseExpiresAt = rig.Fixture.Clock.GetUtcNow().AddDays(1),
            });
            await db.SaveChangesAsync();
        }

        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(15));
        Assert.Empty(rig.Hook.Of("release"));
    }

    [Fact]
    public async Task AScanTheWallsOwnRunnerTakes_DoesNotKeepTheComputerOn()
    {
        using var rig = await WakeRig.CreateAsync();
        var runner = await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var first = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();
        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(1));
        await rig.SetJobAsync(first, GpuJobStatus.Succeeded);
        var (own, _) = await rig.Fixture.AddRunnerAsync("own", walls: rig.Harness.WallId);
        await ScanJobSeed.CanProcessScansAsync(rig.Harness, own);
        await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);

        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(11), runner, own);

        Assert.Single(rig.Hook.Of("release"));
    }

    [Fact]
    public async Task AWakeInFlight_KeepsItsLine_AndTheOrdinaryPushAway_WhenARunnerThatCannotTakeTheScanComesOnline()
    {
        var d = WakeRig.DefaultOptions;
        using var rig = await WakeRig.CreateAsync(
            new RunnerWakeOptions { Enabled = true, Url = d.Url, Token = d.Token, Timeout = d.Timeout, BootTime = TimeSpan.FromMinutes(20) });
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        var admin = await ScanRunnerSet.UserAsync(rig.Harness, "second-admin", IdentityRole.Admin);
        var (splatOnly, _) = await rig.Fixture.AddRunnerAsync("splat only", shared: true, online: false, ownerId: admin.Id);
        var job = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();
        Assert.Single(rig.Hook.Of("wake"));

        await rig.StaysOnlineAsync(TimeSpan.FromMinutes(16), splatOnly);

        Assert.Equal("Starting the scan computer (for 16 minutes)…", await rig.StageAsync(job));
        await rig.Fixture.Push.DidNotReceiveWithAnyArgs().NotifyScanWaitingAsync(default, default, default, default);
    }

    [Fact]
    public async Task OnlyScansThatWaitedThroughTheFailedWake_AreTold()
    {
        using var rig = await WakeRig.CreateAsync();
        rig.Hook.Status = HttpStatusCode.Forbidden;
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();
        await rig.SweepAsync();

        var later = await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAfterAsync(TimeSpan.FromMinutes(20));

        await rig.Fixture.Push.Received(1).NotifyScanWakeFailedAsync(rig.Harness.WallId, rig.Harness.Owner.Id);
        Assert.StartsWith("The scan computer did not start", await rig.StageAsync(later));
    }

    [Fact]
    public async Task ARetriedWake_AfterARestart_KeepsItsRequestAndReason()
    {
        using var rig = await WakeRig.CreateAsync();
        rig.Hook.Hang = true;
        await rig.AddInstallationRunnerAsync(TimeSpan.FromDays(2));
        await ScanJobSeed.AddAsync(rig.Fixture, rig.Harness.WallId);
        await rig.SweepAsync();
        rig.Hook.Hang = false;

        var restarted = WakeRig.NewWaker(rig.Harness, WakeRig.DefaultOptions, rig.Hook, rig.Fixture.Clock);
        rig.Fixture.Clock.Advance(TimeSpan.FromSeconds(30));
        await restarted.SweepAsync(new RunnerWakeFacts(null, 1, false), None);

        var (first, second) = (rig.Hook.Calls[0].Body, rig.Hook.Calls[1].Body);
        Assert.Equal(((string?)first["requestId"], "process-scan"), ((string?)second["requestId"], (string?)second["reason"]));
        Assert.Equal(RunnerWakePhase.Waking, (await restarted.StatusAsync(None)).Phase);
    }
}
