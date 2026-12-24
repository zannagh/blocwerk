// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A wall's admins are told once that the server's own runner works on the wall's photos: when it takes the first such job,
/// never for another runner, and without the job depending on it.
/// </summary>
public class DeploymentRunnerNoticeTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task TheFirstJobItTakes_TellsTheWallsAdmins_Once()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var runner = await DeploymentRunnerSupport.RecognitionRunnerAsync(f, RunnerScope.Deployment);
        await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.Runners.Push.DidNotReceiveWithAnyArgs().NotifyServerRunnerStartedAsync(default);

        await TakeAndFinishAsync(f, runner);
        await f.Runners.Push.Received(1).NotifyServerRunnerStartedAsync(h.WallId);

        f.Restart();
        await f.EnqueueAsync(RecognitionLane.Interactive);
        await TakeAndFinishAsync(f, runner);
        await f.Runners.Push.ReceivedWithAnyArgs(1).NotifyServerRunnerStartedAsync(default);
    }

    [Fact]
    public async Task EveryWall_GetsItsOwnNotice()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var other = await f.Runners.AddWallAsync("other", foreign: true);
        var runner = await DeploymentRunnerSupport.RecognitionRunnerAsync(f, RunnerScope.Deployment);

        await f.EnqueueAsync(RecognitionLane.Interactive);
        await TakeAndFinishAsync(f, runner);
        await f.EnqueueAsync(RecognitionLane.Interactive, wallId: other);
        await TakeAndFinishAsync(f, runner);

        await f.Runners.Push.Received(1).NotifyServerRunnerStartedAsync(h.WallId);
        await f.Runners.Push.Received(1).NotifyServerRunnerStartedAsync(other);
    }

    [Theory]
    [InlineData("own")]
    [InlineData("instance")]
    public async Task AnotherRunner_TellsNobody(string kind)
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var runner = kind == "own"
            ? await f.RunnerAsync("own")
            : await DeploymentRunnerSupport.RecognitionRunnerAsync(f, RunnerScope.Instance);
        await f.EnqueueAsync(RecognitionLane.Interactive);

        await TakeAndFinishAsync(f, runner);

        await f.Runners.Push.DidNotReceiveWithAnyArgs().NotifyServerRunnerStartedAsync(default);
        Assert.Null(await NoticeAtAsync(h));
    }

    [Fact]
    public async Task ANoticeThatFails_LeavesTheRunnerItsJob()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        f.Runners.Push.NotifyServerRunnerStartedAsync(default).ReturnsForAnyArgs(Task.FromException(new InvalidOperationException("push down")));
        var runner = await DeploymentRunnerSupport.RecognitionRunnerAsync(f, RunnerScope.Deployment);
        var job = await f.EnqueueAsync(RecognitionLane.Interactive);

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(runner, None))?.Id);
        Assert.Equal(f.Clock.GetUtcNow(), await NoticeAtAsync(h));
    }

    private static async Task TakeAndFinishAsync(RecognitionFixture f, GpuRunner runner)
    {
        var job = await f.Queue.TryClaimAsync(runner, None);
        Assert.NotNull(job);
        await f.Queue.ResultAsync(runner, job.Id, "{}", None);
    }

    private static async Task<DateTimeOffset?> NoticeAtAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).Select(w => w.DeploymentRunnerNoticeAt).SingleAsync();
    }
}
