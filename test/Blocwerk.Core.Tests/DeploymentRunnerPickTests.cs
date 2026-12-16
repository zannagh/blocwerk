// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Tests.Scan.Runners;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.DeploymentRunnerSupport;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The deployment runner takes the 3D jobs of any wall that did not opt out, without an approval, but last: it waits while
/// one of the wall's own or approved shared runners that could take the job is online, not paused and idle.
/// </summary>
public class DeploymentRunnerPickTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AWallWithoutRunnersOrApprovals_GetsItsSplatJobTrainedByTheDeploymentRunner()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var deployment = await OnlineAsync(f);
        var job = await f.AddJobAsync(h.WallId);

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(deployment, null, None))?.Id);
    }

    [Theory]
    [InlineData("own", "idle", false)]
    [InlineData("own", "paused", true)]
    [InlineData("own", "busy", true)]
    [InlineData("own", "recognizing", true)]
    [InlineData("own", "failed", true)]
    [InlineData("shared", "idle", false)]
    [InlineData("shared", "paused", true)]
    [InlineData("shared", "busy", true)]
    [InlineData("shared", "failed", true)]
    public async Task TheDeploymentRunnerWaits_WhileAnOwnOrApprovedRunnerIsIdle(string kind, string state, bool takes)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var preferred = await PreferredAsync(f, kind);
        var deployment = await OnlineAsync(f);
        var job = await PutInStateAsync(f, preferred, state);

        var claimed = await f.Queue.TryClaimAsync(deployment, null, None);

        Assert.Equal(takes ? job.Id : null, claimed?.Id);
    }

    [Fact]
    public async Task AnOwnRunnerThatDownloadsLessThanTheBundle_DoesNotHoldTheDeploymentRunnerBack()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (own, _) = await f.AddRunnerAsync("own", walls: h.WallId);
        var deployment = await OnlineAsync(f);
        var job = await f.AddJobAsync(h.WallId);

        Assert.Null(await f.Queue.TryClaimRequestAsync(own, new RunnerClaimRequest(null, MaxBundleBytes: 1), None));

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(deployment, null, None))?.Id);
    }

    [Fact]
    public async Task ASharedRunnerThatHoldsBackForTheWallsBusyOwnRunner_DoesNotHoldTheDeploymentRunnerBack()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var own = await PreferredAsync(f, "own");
        var shared = await PreferredAsync(f, "shared");
        var deployment = await OnlineAsync(f);
        var held = await f.AddJobAsync(h.WallId);
        Assert.Equal(held.Id, (await f.Queue.TryClaimAsync(own, null, None))?.Id);
        var job = await f.AddJobAsync(h.WallId);

        Assert.Null(await f.Queue.TryClaimAsync(shared, null, None));

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(deployment, null, None))?.Id);
    }

    [Fact]
    public async Task AnOptedOutWall_IsNeverServed_NotEvenWithNoOtherRunner()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var deployment = await OnlineAsync(f, "splat,process-scan,process-scan-create");
        await OptOutAsync(f, h.WallId);
        await f.AddJobAsync(h.WallId);
        await ScanJobSeed.AddAsync(f, h.WallId);

        Assert.Null(await f.Queue.TryClaimAsync(deployment, null, None));
        Assert.False(await f.Queue.HasEligibleRunnerOnlineAsync(h.WallId, SplatQuality.Draft, None));
    }

    [Fact]
    public async Task AWallThatOptsOut_WhileTheJobRuns_TakesItBack()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var deployment = await OnlineAsync(f);
        var job = await f.AddJobAsync(h.WallId);
        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(deployment, null, None))?.Id);

        await OptOutAsync(f, h.WallId);

        Assert.Equal(RunnerJobOutcome.Gone, (await f.Queue.BundleForRunnerAsync(deployment, job.Id, None)).Outcome);
    }

    [Fact]
    public async Task AutoMode_SendsTheWallToARunner_WithOnlyTheDeploymentRunnerOnline()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        Assert.False(await f.Queue.HasEligibleRunnerOnlineAsync(h.WallId, SplatQuality.Draft, None));

        await OnlineAsync(f);

        Assert.True(await f.Queue.HasEligibleRunnerOnlineAsync(h.WallId, SplatQuality.Draft, None));
    }

    [Fact]
    public async Task TheClaimOverBothQueues_GivesTheDeploymentRunnerA3DJob()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var deployment = await OnlineAsync(f);
        var job = await f.AddJobAsync(h.WallId);
        var recognition = new RecognitionQueue(
            h.RootContextFactory, f.Files, new RecognitionQueueOptions(), f.Queue, new GpuJobSignal(),
            new RecognitionWaiters(), NullLogger<RecognitionQueue>.Instance, f.Clock);

        var claim = await new RunnerClaimDispatcher(f.Queue, recognition, new GpuJobSignal()).ClaimOnceAsync(deployment, null, None);

        Assert.Equal(job.Id, claim?.JobId);
    }

    /// <summary>An own runner of the harness wall, or a shared runner of another user the wall approved; online, able to splat.</summary>
    private static async Task<GpuRunner> PreferredAsync(RunnerFixture f, string kind)
    {
        if (kind == "own")
        {
            return (await f.AddRunnerAsync("own", walls: f.Harness.WallId)).Runner;
        }

        var friend = await ScanRunnerSet.UserAsync(f.Harness, "friend", IdentityRole.User);
        var shared = (await f.AddRunnerAsync("shared", shared: true, ownerId: friend.Id)).Runner;
        await f.ApproveAsync(f.Harness.WallId, shared);
        return shared;
    }

    /// <summary>Puts <paramref name="preferred"/> in <paramref name="state"/>; returns the queued job the deployment runner may want.</summary>
    private static async Task<GpuJob> PutInStateAsync(RunnerFixture f, GpuRunner preferred, string state)
    {
        switch (state)
        {
            case "paused":
                await PauseAsync(f, preferred);
                break;
            case "busy":
                var held = await f.AddJobAsync(f.Harness.WallId);
                Assert.Equal(held.Id, (await f.Queue.TryClaimAsync(preferred, null, None))?.Id);
                break;
            case "recognizing":
                await using (var db = f.Harness.CreateContext())
                {
                    db.RecognitionJobs.Add(new RecognitionJob
                    {
                        Kind = "detect", WallId = f.Harness.WallId, InputSha256 = "00", Status = GpuJobStatus.Running,
                        ClaimedByRunnerId = preferred.Id, CreatedAt = f.Clock.GetUtcNow(),
                    });
                    await db.SaveChangesAsync();
                }

                break;
            case "failed":
                var failed = await f.AddJobAsync(f.Harness.WallId);
                Assert.Equal(failed.Id, (await f.Queue.TryClaimAsync(preferred, null, None))?.Id);
                await f.Queue.FailAsync(preferred, failed.Id, new RunnerFailure("CUDA out of memory", Retryable: true), None);
                return failed;
        }

        return await f.AddJobAsync(f.Harness.WallId);
    }
}
