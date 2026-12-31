// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>Who takes a job when a wall has its own runner: sections, head starts, memory, shared runners.</summary>
public class OwnRunnerClaimRuleTests
{
    [Fact]
    public async Task AGymRunner_ClaimsDownloadsAndAnswers_ASectionsJob()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var runner = await f.RunnerAsync("gym", walls: [await f.Runners.AddWallAsync("another")]);
        var (_, section) = await OwnRunnerFirstTests.GymSectionAsync(h, runner);
        var job = await f.EnqueueAsync(RecognitionLane.Interactive, wallId: section);

        var claimed = await f.Queue.TryClaimAsync(runner, CancellationToken.None);

        Assert.Equal(job.Id, claimed?.Id);
        var (outcome, _) = await f.Queue.InputForRunnerAsync(runner, job.Id, CancellationToken.None);
        Assert.Equal(RunnerJobOutcome.Ok, outcome);
        Assert.Equal(RunnerJobOutcome.Ok, await f.Queue.ResultAsync(runner, job.Id, "{}", CancellationToken.None));
    }

    [Fact]
    public async Task InTheBackground_TheServersRunnerWaitsTwoMinutes()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var pod = InstanceProcesses.Process(await InstanceProcesses.RunnerAsync(f), "pod");
        var own = await f.RunnerAsync("own");
        var job = await f.EnqueueAsync(RecognitionLane.Background);

        f.Clock.Advance(f.Options.OwnHeadStartBackground - TimeSpan.FromSeconds(5));
        await f.Runners.MarkOnlineAsync(own, f.Clock.GetUtcNow());
        Assert.Null(await f.Queue.TryClaimAsync(pod, CancellationToken.None));
        f.Clock.Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(pod, CancellationToken.None))?.Id);
    }

    [Fact]
    public async Task AnApprovedSharedRunner_LeavesTheJobToTheOwnRunner_AsIn3D()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var shared = await ApprovedSharedRunnerAsync(f);
        await f.RunnerAsync("own");
        var job = await f.EnqueueAsync(RecognitionLane.Interactive);

        Assert.Null(await f.Queue.TryClaimAsync(shared, CancellationToken.None));
        f.Clock.Advance(f.Options.OwnHeadStartInteractive);

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(shared, CancellationToken.None))?.Id);
    }

    [Fact]
    public async Task AnOwnRunnerTooSmallForTheJob_HoldsNobodyBack()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var pod = InstanceProcesses.Process(await InstanceProcesses.RunnerAsync(f), "pod");
        await f.RunnerAsync("own", memoryBudgetMb: 100);
        var job = await f.EnqueueAsync(RecognitionLane.Interactive, memoryMb: 1000);

        Assert.False(await f.Queue.OwnRunnerOnlineAsync(h.WallId, job.Kind, CancellationToken.None, memoryMb: 1000));
        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(pod, CancellationToken.None))?.Id);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(8, 2)]
    [InlineData(20, 10)]
    public async Task TheHeadStart_LeavesTheServersRunnerTimeToLook(int claimSeconds, int headStartSeconds)
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(
            h, new RecognitionQueueOptions { InteractiveClaimWait = TimeSpan.FromSeconds(claimSeconds) });
        var pod = InstanceProcesses.Process(await InstanceProcesses.RunnerAsync(f), "pod");
        await f.RunnerAsync("own");
        var job = await f.EnqueueAsync(RecognitionLane.Interactive);

        f.Clock.Advance(TimeSpan.FromSeconds(headStartSeconds));

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(pod, CancellationToken.None))?.Id);
    }

    [Fact]
    public async Task HeldBackJobsOfOneWall_DoNotHideAnotherWallsJob()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var pod = InstanceProcesses.Process(await InstanceProcesses.RunnerAsync(f), "pod");
        var own = await f.RunnerAsync("own");
        var other = await f.Runners.AddWallAsync("another");
        for (var i = 0; i < 55; i++)
        {
            await f.EnqueueAsync(RecognitionLane.Background);
        }

        var job = await f.EnqueueAsync(RecognitionLane.Background, wallId: other);

        // Both seen just now, and every job still inside the background head start.
        await f.Runners.MarkOnlineAsync(own, f.Clock.GetUtcNow());
        await f.Runners.MarkOnlineAsync(pod, f.Clock.GetUtcNow());

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(pod, CancellationToken.None))?.Id);
    }

    [Fact]
    public async Task AGymsRunner_GetsNothingOfAnotherGymsWall()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var runner = await f.RunnerAsync("gym", walls: [await f.Runners.AddWallAsync("another")]);
        await OwnRunnerFirstTests.GymSectionAsync(h, runner);
        var stranger = await f.RunnerAsync("stranger", walls: [await f.Runners.AddWallAsync("third")]);
        var (_, theirs) = await OwnRunnerFirstTests.GymSectionAsync(h, stranger);
        await f.EnqueueAsync(RecognitionLane.Interactive, wallId: theirs);

        Assert.Null(await f.Queue.TryClaimAsync(runner, CancellationToken.None));
    }

    [Fact]
    public async Task DeletingAGym_WithARunnerLinked_TakesTheLinkAndKeepsTheRunner()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var runner = await f.RunnerAsync("gym", walls: [await f.Runners.AddWallAsync("another")]);
        var (gym, section) = await OwnRunnerFirstTests.GymSectionAsync(h, runner);
        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == section).ExecuteDeleteAsync();

        await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gym).ExecuteDeleteAsync();

        Assert.Empty(db.GpuRunnerGyms);
        Assert.True(await db.GpuRunners.AnyAsync(r => r.Id == runner.Id));
    }

    private static async Task<GpuRunner> ApprovedSharedRunnerAsync(RecognitionFixture f)
    {
        var runner = await f.RunnerAsync("shared", walls: [await f.Runners.AddWallAsync("elsewhere")]);
        await using var db = f.Harness.CreateContext();
        await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.SharedWithOtherWalls, true));
        await f.Runners.ApproveAsync(f.Harness.WallId, runner);
        return runner;
    }
}
