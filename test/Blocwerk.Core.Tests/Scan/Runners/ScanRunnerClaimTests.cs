// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// Who claims a wall's scan job, in the queue: the wall's own runner when it is online, not paused and idle; else the
/// installation's runner (owned and shared by a site admin). A runner a user who is no site admin shared (even approved by
/// the wall) and another user's private runner never get it.
/// </summary>
public class ScanRunnerClaimTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData("online", "own")]
    [InlineData("offline", "installation")]
    [InlineData("paused", "installation")]
    [InlineData("busy", "installation")]
    [InlineData("none", "installation")]
    public async Task TheWallsOwnRunnerIsPreferred_TheInstallationsRunnerIsTheFallback(string own, string claimer)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, own);
        var job = await ScanJobSeed.AddAsync(f, h.WallId);

        Assert.Null(await f.Queue.TryClaimAsync(runners["friend"], null, None));
        Assert.Null(await f.Queue.TryClaimAsync(runners["private"], null, None));
        var first = await f.Queue.TryClaimAsync(runners["installation"], null, None);
        var second = runners.TryGetValue("own", out var ownRunner) ? await f.Queue.TryClaimAsync(ownRunner, null, None) : null;

        var winner = claimer == "own" ? second : first;
        Assert.Equal(job.Id, winner?.Id);
        Assert.Null(claimer == "own" ? first : second);
        Assert.Equal(WallCaptureStatus.Processing, await ScanJobSeed.ScanStatusAsync(h, job.CaptureId));
    }

    [Fact]
    public async Task AScanJobGivenBack_WaitsAgain_AndOnlyItsRunnersMayFetchItsFiles()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, "online");
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(runners["own"], null, None))?.Id);

        Assert.Equal(RunnerJobOutcome.NotYours, (await f.Queue.ScanFileForRunnerAsync(runners["friend"], job.Id, ScanJobSeed.Video, None)).Outcome);
        var (outcome, path, sha) = await f.Queue.ScanFileForRunnerAsync(runners["own"], job.Id, ScanJobSeed.Video, None);
        Assert.Equal((RunnerJobOutcome.Ok, ScanJobSeed.Sha(ScanJobSeed.Files[ScanJobSeed.Video])), (outcome, sha));
        Assert.Equal(ScanJobSeed.Files[ScanJobSeed.Video], await File.ReadAllBytesAsync(path!));
        Assert.Equal(RunnerJobOutcome.NotYours, (await f.Queue.ScanFileForRunnerAsync(runners["own"], job.Id, "video/other.mov", None)).Outcome);

        await f.Queue.FailAsync(runners["own"], job.Id, new RunnerFailure("the PC is going to sleep", Retryable: true, Shutdown: true), None);

        Assert.Equal(WallCaptureStatus.ProcessingQueued, await ScanJobSeed.ScanStatusAsync(h, job.CaptureId));
    }

    [Fact]
    public async Task TheInstallationsRunner_TakesNoScanBeyondTheBundleSizeItDownloads()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, "none");
        var job = await ScanJobSeed.AddAsync(f, h.WallId);

        Assert.Null(await f.Queue.TryClaimRequestAsync(runners["installation"], new RunnerClaimRequest(null, MaxBundleBytes: 2), None));
        Assert.Equal(job.Id, (await f.Queue.TryClaimRequestAsync(runners["installation"], new RunnerClaimRequest(null, MaxBundleBytes: 3), None))?.Id);
    }

    [Fact]
    public async Task AScanJobThatEnds_DropsItsFileList()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, "online");
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        await f.Queue.TryClaimAsync(runners["own"], null, None);
        await f.Queue.ScanFileForRunnerAsync(runners["own"], job.Id, ScanJobSeed.Video, None);
        Assert.Equal(1, f.Queue.ScanJobFiles.Count);

        await f.Queue.FailAsync(runners["own"], job.Id, new RunnerFailure("out of memory", Retryable: false), None);

        Assert.Equal(0, f.Queue.ScanJobFiles.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AScanThatWaitsAQuarterOfAnHour_TellsItsUploaderWhy(bool runnerOnline)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        if (runnerOnline)
        {
            await ScanRunnerSet.CreateAsync(f, "online");
        }

        await ScanJobSeed.AddAsync(f, h.WallId);

        // Nobody claims: an own runner that is online and idle keeps the installation's fallback away.
        f.Clock.Advance(GpuJobQueue.ScanRunnerWaitNotice + TimeSpan.FromMinutes(1));
        await using (var db = h.CreateContext())
        {
            foreach (var runner in await db.GpuRunners.Where(r => r.LastSeenAt != null).ToListAsync())
            {
                runner.LastSeenAt = f.Clock.GetUtcNow();
            }

            await db.SaveChangesAsync();
        }

        await f.Queue.SweepAsync(None);
        await f.Queue.SweepAsync(None);

        await f.Push.Received(1).NotifyScanWaitingAsync(h.WallId, Arg.Any<Guid>(), runnerOnline, (int)GpuJobQueue.ScanRunnerWaitNotice.TotalMinutes);
        await f.Push.DidNotReceive().NotifyNoRunnerAsync(Arg.Any<Guid>(), Arg.Any<Guid>());
    }
}
