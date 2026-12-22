// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The deployment runner in the recognition queue: it serves every wall that did not opt out, and always last, behind the
/// instance runner and the wall's own and approved ones.
/// </summary>
public class DeploymentRunnerRecognitionTests
{
    private const string InstanceKey = "instance-key-for-tests-0123456789abcdefghijk";
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AWallWithoutRunners_IsServed_UnlessItOptedOut()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var deployment = await OnlineAsync(f, RunnerScope.Deployment);
        var optedOut = await f.Runners.AddWallAsync("opted out", foreign: true);
        await DeploymentRunnerSupport.OptOutAsync(f.Runners, optedOut);
        await f.EnqueueAsync(RecognitionLane.Interactive, wallId: optedOut);

        Assert.Null(await f.Queue.TryClaimAsync(deployment, None));

        var job = await f.EnqueueAsync(RecognitionLane.Interactive);
        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(deployment, None))?.Id);
    }

    [Fact]
    public async Task ItTakesOnlyWhatItAdvertises()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var deployment = await OnlineAsync(f, RunnerScope.Deployment, RecognitionKinds.Markers);
        await f.EnqueueAsync(RecognitionLane.Interactive, RecognitionKinds.DetectHolds);

        Assert.Null(await f.Queue.TryClaimAsync(deployment, None));
    }

    [Theory]
    [InlineData("instance", "idle", false)]
    [InlineData("instance", "busy", true)]
    [InlineData("instance", "paused", true)]
    [InlineData("instance", "offline", true)]
    [InlineData("instance", "failed", true)]
    [InlineData("instance", "unable", true)]
    [InlineData("own", "idle", false)]
    [InlineData("own", "busy", true)]
    [InlineData("own", "training", true)]
    [InlineData("own", "paused", true)]
    [InlineData("own", "failed", true)]
    [InlineData("own", "unable", true)]
    public async Task ItWaits_WhileAnotherRunnerCouldTakeTheJob(string kind, string state, bool takes)
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var other = kind == "own" ? await f.RunnerAsync("own") : await OnlineAsync(f, RunnerScope.Instance);
        if (state == "busy")
        {
            await f.EnqueueAsync(RecognitionLane.Interactive);
            Assert.NotNull(await f.Queue.TryClaimAsync(other, None));
        }

        var job = await f.EnqueueAsync(RecognitionLane.Interactive);
        await PutAsync(f, other, job, state);
        var deployment = await OnlineAsync(f, RunnerScope.Deployment);

        Assert.Equal(takes ? job.Id : null, (await f.Queue.TryClaimAsync(deployment, None))?.Id);
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, "own")]
    public async Task AJobAnOwnRunnerFailed_IsLeftToTheDeploymentRunner_UnlessTheWallOptedOut(bool optOut, string? takenBy)
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var own = await f.RunnerAsync("own");
        await OnlineAsync(f, RunnerScope.Deployment);
        var job = await f.EnqueueAsync(RecognitionLane.Interactive);
        await PutAsync(f, own, job, "failed");
        if (optOut)
        {
            await DeploymentRunnerSupport.OptOutAsync(f.Runners, h.WallId);
        }

        Assert.Equal(takenBy is null ? null : job.Id, (await f.Queue.TryClaimAsync(own, None))?.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AJobTheInstanceRunnerFailed_IsTriedAgain_WhileTheDeploymentRunnerTrains(bool training)
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var instance = await OnlineAsync(f, RunnerScope.Instance);
        var deployment = await OnlineAsync(f, RunnerScope.Deployment);
        var job = await f.EnqueueAsync(RecognitionLane.Interactive);
        await PutAsync(f, instance, job, "failed");
        if (training)
        {
            await DeploymentRunnerSupport.HeldJobAsync(f.Runners, deployment.Id);
        }

        Assert.Equal(training ? job.Id : null, (await f.Queue.TryClaimAsync(instance, None))?.Id);
    }

    private static async Task PutAsync(RecognitionFixture f, GpuRunner runner, RecognitionJob job, string state)
    {
        await using var db = f.Harness.CreateContext();
        var row = db.GpuRunners.Where(r => r.Id == runner.Id);
        switch (state)
        {
            case "paused":
                await row.ExecuteUpdateAsync(s => s.SetProperty(r => r.Paused, true));
                break;
            case "offline":
                var longAgo = f.Clock.GetUtcNow().AddDays(-1);
                await row.ExecuteUpdateAsync(s => s.SetProperty(r => r.LastSeenAt, longAgo));
                break;
            case "unable":
                await row.ExecuteUpdateAsync(s => s.SetProperty(r => r.Capabilities, RecognitionKinds.DetectHolds));
                break;
            case "training":
                await DeploymentRunnerSupport.HeldJobAsync(f.Runners, runner.Id);
                break;
            case "failed":
                var failed = $"[\"{runner.Id}\"]";
                await db.RecognitionJobs.Where(j => j.Id == job.Id).ExecuteUpdateAsync(s => s.SetProperty(j => j.FailedRunnerIdsJson, failed));
                break;
        }
    }

    private static async Task<GpuRunner> OnlineAsync(RecognitionFixture f, RunnerScope scope, string? capabilities = null)
    {
        var runner = scope == RunnerScope.Instance
            ? (await DeploymentRunnerSupport.RegisterInstanceAsync(f.Runners, DeploymentRunnerSupport.RecognitionOptions(InstanceKey)))!
            : (await DeploymentRunnerSupport.RegisterAsync(f.Runners, DeploymentRunnerSupport.Enabled()))!;
        runner.Capabilities = capabilities ?? string.Join(',', RecognitionKinds.All);
        runner.MemoryBudgetMb = 2048;
        runner.LastSeenAt = f.Clock.GetUtcNow();
        await using var db = f.Harness.CreateContext();
        await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s
            .SetProperty(r => r.Capabilities, runner.Capabilities)
            .SetProperty(r => r.MemoryBudgetMb, runner.MemoryBudgetMb)
            .SetProperty(r => r.LastSeenAt, runner.LastSeenAt));
        return runner;
    }
}
