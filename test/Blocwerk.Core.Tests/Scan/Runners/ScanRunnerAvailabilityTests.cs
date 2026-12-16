// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Tests.Scan.Processing;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// The up-front notice: whether a runner can process a wall's scan now, by the claim's rules, in the words the start dialog,
/// the API and the job's waiting line share. Starting is never blocked.
/// </summary>
public class ScanRunnerAvailabilityTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task NoRunnerAtAll_AndOnlyAnOfflineOne_AreNone_WithTheSentence()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        Assert.Equal(ScanRunnerAvailability.None(ScanRunnerNoneReason.NoRunner, null), await AskAsync(f, create: false));

        var (offline, _) = await f.AddRunnerAsync("own", online: false, walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, offline);

        var answer = await AskAsync(f, create: false);
        Assert.Equal((ScanRunnerState.None, ScanRunnerNoneReason.NoRunner), (answer.State, answer.Reason));
        Assert.Equal(
            "No scan computer is online right now. The scan waits in the queue and starts when one comes online.", answer.Message);
    }

    [Theory]
    [InlineData("own")]
    [InlineData("installation")]
    public async Task AnAbleUnpausedRunnerOnline_OfTheWallOrTheInstallation_IsOnline_WithNoNotice(string kind)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var admin = await ScanRunnerSet.UserAsync(h, "site-admin", IdentityRole.Admin);
        var (runner, _) = kind == "own"
            ? await f.AddRunnerAsync("own", walls: h.WallId)
            : await f.AddRunnerAsync("pc", shared: true, ownerId: admin.Id);
        await ScanJobSeed.CanProcessScansAsync(h, runner);

        var answer = await AskAsync(f, create: false);

        Assert.Equal((ScanRunnerState.Online, (ScanRunnerNoneReason?)null, (string?)null), (answer.State, answer.Reason, answer.Message));
        Assert.Equal(runner.LastSeenAt, answer.LastSeenAt);
    }

    [Fact]
    public async Task ARunnerThatCannotProcessScans_OrIsSharedByANonAdmin_DoesNotCount()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var friend = await ScanRunnerSet.UserAsync(h, "friend", IdentityRole.User);
        await f.AddRunnerAsync("splat-only", walls: h.WallId);
        var (shared, _) = await f.AddRunnerAsync("friend", shared: true, ownerId: friend.Id);
        await ScanJobSeed.CanProcessScansAsync(h, shared);

        Assert.Equal(ScanRunnerNoneReason.NoRunner, (await AskAsync(f, create: false)).Reason);
    }

    [Fact]
    public async Task OnlyPausedRunnersOnline_SayPaused()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("own", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        await using (var db = h.CreateContext())
        {
            await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Paused, true));
        }

        var answer = await AskAsync(f, create: false);

        Assert.Equal((ScanRunnerState.None, ScanRunnerNoneReason.Paused), (answer.State, answer.Reason));
        Assert.Equal("The scan computers are paused right now. The scan waits in the queue and starts when one is resumed.", answer.Message);
    }

    [Fact]
    public async Task ACreateScan_WithNoCreateCapableRunner_SaysSo_WhileAnUpdateScanIsOnline()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("own", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);

        var create = await AskAsync(f, create: true);

        Assert.Equal((ScanRunnerState.None, ScanRunnerNoneReason.NoCreateRunner), (create.State, create.Reason));
        Assert.Equal("No scan computer can make a wall's first 3D model yet. The scan waits in the queue until one can.", create.Message);
        Assert.Equal(ScanRunnerState.Online, (await AskAsync(f, create: false)).State);

        await ScanJobSeed.CanProcessScansAsync(h, runner, "splat,process-scan,process-scan-create");
        Assert.Equal(ScanRunnerState.Online, (await AskAsync(f, create: true)).State);
    }

    [Fact]
    public async Task TheStartDialogsInfo_AndTheStartResponse_CarryIt_AndStartStillQueuesTheJob()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();

        var info = await p.Service.GetInfoAsync(h.WallId, scanId, None);
        var jobId = await p.Service.StartAsync(h.WallId, scanId, null, None);

        Assert.Equal((ScanRunnerState.None, (string?)null), (info.Runner!.State, info.Blocked));
        Assert.Equal(info.Runner, await p.Service.RunnerAvailabilityAsync(h.WallId, None));
        Assert.Equal(GpuJobStatus.Queued, (await p.JobAsync(jobId)).Status);
    }

    [Fact]
    public async Task TheSweepsWaitingLine_UsesTheSameWords_AndCountsRunnersOnceOneIsOnline()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var job = await ScanJobSeed.AddAsync(f, h.WallId);

        await f.Queue.SweepAsync(None);
        Assert.Equal(ScanRunnerAvailability.NoRunnerText, await StageAsync(h, job.Id));

        var (runner, _) = await f.AddRunnerAsync("own", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        await f.Queue.SweepAsync(None);
        Assert.Equal("waiting for a 3D runner (1 online)", await StageAsync(h, job.Id));
    }

    [Fact]
    public async Task AnAbleRunnerOnline_ThatHoldsAnotherJob_IsBusy_AndTheSweepsLineSaysTheSame()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("own", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        var splat = await f.AddJobAsync(h.WallId);
        Assert.Equal(splat.Id, (await f.Queue.TryClaimAsync(runner, null, None))?.Id);
        var job = await ScanJobSeed.AddAsync(f, h.WallId);

        var answer = await AskAsync(f, create: false);
        await f.Queue.SweepAsync(None);

        Assert.Equal((ScanRunnerState.Busy, ScanRunnerAvailability.BusyText), (answer.State, answer.Message));
        Assert.Equal("The scan computer is busy with another job. Your scan starts when it is done.", await StageAsync(h, job.Id));
    }

    [Fact]
    public async Task ARunnerThatHoldsARecognitionJob_IsBusy_Too()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("own", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        await using (var db = h.CreateContext())
        {
            db.RecognitionJobs.Add(new RecognitionJob
            {
                Kind = "hold-detection", WallId = h.WallId, InputSha256 = "00", Status = GpuJobStatus.Running, ClaimedByRunnerId = runner.Id,
            });
            await db.SaveChangesAsync();
        }

        Assert.Equal(ScanRunnerState.Busy, (await AskAsync(f, create: false)).State);
    }

    [Theory]
    [InlineData(false, true, ScanRunnerAvailability.PausedText)]
    [InlineData(true, false, ScanRunnerAvailability.NoCreateRunnerText)]
    public async Task ThePausedAndNoCreateRunnerLines_OfTheSweep_AreTheSameWordsAsTheNotice(bool create, bool paused, string text)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("own", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        if (paused)
        {
            await using var db = h.CreateContext();
            await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Paused, true));
        }

        var job = await ScanJobSeed.AddAsync(f, h.WallId, create);
        await f.Queue.SweepAsync(None);

        Assert.Equal(text, (await AskAsync(f, create)).Message);
        Assert.Equal(text, await StageAsync(h, job.Id));
    }

    private static async Task<ScanRunnerAvailability> AskAsync(RunnerFixture f, bool create)
    {
        await using var db = f.Harness.CreateContext();
        return await f.Queue.ScanRunnerAvailabilityAsync(db, f.Harness.WallId, create, None);
    }

    private static async Task<string?> StageAsync(WallTestHarness h, Guid jobId)
    {
        await using var db = h.CreateContext();
        return (await db.GpuJobs.SingleAsync(j => j.Id == jobId)).Stage;
    }
}
