// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// A scan job after a failure, and an older scan job: an own runner that failed the job does not keep the installation's
/// runner away (each would otherwise leave it to the other for a quarter of an hour), and a scan job queued before runners
/// processed scans (it still says High) is taken by a runner of any quality cap.
/// </summary>
public class ScanRunnerRetryTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AnOwnRunnerThatFailedTheScan_LeavesIt_AndTheInstallationsRunnerTakesItAtOnce()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, "online");
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(runners["own"], null, None))?.Id);
        await f.Queue.FailAsync(runners["own"], job.Id, new RunnerFailure("out of memory", Retryable: true), None);

        var again = await f.Queue.TryClaimAsync(runners["own"], null, None);
        var fallback = await f.Queue.TryClaimAsync(runners["installation"], null, None);

        Assert.Null(again);
        Assert.Equal(job.Id, fallback?.Id);
    }

    [Fact]
    public async Task AnOwnRunnerThatDidNotFailTheScan_StillKeepsTheInstallationsRunnerAway()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, "online");
        var (second, _) = await f.AddRunnerAsync("second", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, second);
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        await f.Queue.TryClaimAsync(runners["own"], null, None);
        await f.Queue.FailAsync(runners["own"], job.Id, new RunnerFailure("out of memory", Retryable: true), None);

        Assert.Null(await f.Queue.TryClaimAsync(runners["installation"], null, None));
        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(second, null, None))?.Id);
    }

    [Fact]
    public async Task AScanJobQueuedAsHigh_IsTakenByARunnerCappedBelowIt()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("laptop", maxQuality: "draft", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        await using (var db = h.CreateContext())
        {
            await db.GpuJobs.Where(j => j.Id == job.Id).ExecuteUpdateAsync(s => s.SetProperty(j => j.Quality, SplatQuality.High));
        }

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(runner, null, None))?.Id);
    }
}
