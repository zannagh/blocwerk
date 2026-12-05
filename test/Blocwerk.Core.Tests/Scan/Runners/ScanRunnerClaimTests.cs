// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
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
        var runners = await RunnersAsync(f, own);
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
        var runners = await RunnersAsync(f, "online");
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
        var runners = await RunnersAsync(f, "none");
        var job = await ScanJobSeed.AddAsync(f, h.WallId);

        Assert.Null(await f.Queue.TryClaimRequestAsync(runners["installation"], new RunnerClaimRequest(null, MaxBundleBytes: 2), None));
        Assert.Equal(job.Id, (await f.Queue.TryClaimRequestAsync(runners["installation"], new RunnerClaimRequest(null, MaxBundleBytes: 3), None))?.Id);
    }

    [Fact]
    public async Task AScanJobThatEnds_DropsItsFileList()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await RunnersAsync(f, "online");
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
            await RunnersAsync(f, "online");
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

    /// <summary>
    /// The runners of a case: the wall's own (in <paramref name="own"/>'s state, or none), the installation's, a runner a
    /// non-admin shared and the wall approved, and another user's private runner of their own wall. All may process scans.
    /// </summary>
    private static async Task<Dictionary<string, GpuRunner>> RunnersAsync(RunnerFixture f, string own)
    {
        var h = f.Harness;
        var admin = await UserAsync(h, "site-admin", IdentityRole.Admin);
        var friend = await UserAsync(h, "friend", IdentityRole.User);
        var runners = new Dictionary<string, GpuRunner>
        {
            ["installation"] = (await f.AddRunnerAsync("pc", shared: true, ownerId: admin.Id)).Runner,
            ["friend"] = (await f.AddRunnerAsync("friend", shared: true, ownerId: friend.Id)).Runner,
            ["private"] = (await f.AddRunnerAsync("private", ownerId: friend.Id, walls: await WallOfAsync(h, friend))).Runner,
        };
        await f.ApproveAsync(h.WallId, runners["friend"]);
        if (own != "none")
        {
            runners["own"] = (await f.AddRunnerAsync("own", online: own != "offline", walls: h.WallId)).Runner;
        }

        foreach (var runner in runners.Values)
        {
            await ScanJobSeed.CanProcessScansAsync(h, runner);
        }

        if (own == "paused")
        {
            await using var db = h.CreateContext();
            await db.GpuRunners.Where(r => r.Id == runners["own"].Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Paused, true));
        }

        if (own == "busy")
        {
            var splat = await f.AddJobAsync(h.WallId);
            Assert.Equal(splat.Id, (await f.Queue.TryClaimAsync(runners["own"], null, None))?.Id);
        }

        return runners;
    }

    private static async Task<Guid> WallOfAsync(WallTestHarness h, User owner)
    {
        await using var db = h.CreateContext();
        var wall = new Wall { Name = $"{owner.DisplayName}'s wall", OwnerId = owner.Id };
        db.Walls.Add(wall);
        await db.SaveChangesAsync();
        return wall.Id;
    }

    private static async Task<User> UserAsync(WallTestHarness h, string name, IdentityRole role)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = $"{name}-{Guid.NewGuid():N}", DisplayName = name, Role = role };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }
}
