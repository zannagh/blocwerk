// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Remote;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A wall's own runners come first: the server's own runner leaves a job to them for a head start while one is online, and a
/// gym's runner is own for every wall of the gym, sections included, while its owner is an admin of the gym.
/// </summary>
public class OwnRunnerFirstTests
{
    [Fact]
    public async Task TheInstanceRunner_LeavesAJobToAnOnlineOwnRunner_UntilTheHeadStartIsOver()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var pod = InstanceProcesses.Process(await InstanceProcesses.RunnerAsync(f), "pod");
        await f.RunnerAsync("own");
        var job = await f.EnqueueAsync(RecognitionLane.Interactive);

        Assert.Null(await f.Queue.TryClaimAsync(pod, CancellationToken.None));
        f.Clock.Advance(f.Options.OwnHeadStartInteractive);

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(pod, CancellationToken.None))?.Id);
    }

    [Fact]
    public async Task WithTheOwnRunnerOffline_TheInstanceRunnerTakesTheJobAtOnce()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var pod = InstanceProcesses.Process(await InstanceProcesses.RunnerAsync(f), "pod");
        await f.RunnerAsync("own");
        f.Clock.Advance(f.Runners.Queue.Options.OnlineWindow + TimeSpan.FromSeconds(1));
        var job = await f.EnqueueAsync(RecognitionLane.Interactive);

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(pod, CancellationToken.None))?.Id);
    }

    [Fact]
    public async Task AGymsRunner_ServesEveryWallOfTheGym_WhileItsOwnerIsAGymAdmin()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var runner = await f.RunnerAsync("gym", walls: [await f.Runners.AddWallAsync("another")]);
        var (gym, section) = await GymSectionAsync(h, runner);
        var job = await f.EnqueueAsync(RecognitionLane.Background, wallId: section);

        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(runner, CancellationToken.None))?.Id);
        Assert.True(await f.Queue.OwnRunnerOnlineAsync(section, RecognitionKinds.Markers, CancellationToken.None));

        await using (var db = h.CreateContext())
        {
            await db.GymMembers.IgnoreQueryFilters().Where(m => m.GymId == gym).ExecuteDeleteAsync();
        }

        Assert.False(await f.Queue.OwnRunnerOnlineAsync(section, RecognitionKinds.Markers, CancellationToken.None));
    }

    [Fact]
    public async Task InProcessMode_AWallsJobsGoThroughTheQueue_OnlyWhileItsOwnRunnerIsOnline()
    {
        using var h = new WallTestHarness();
        using var f = await FakeRecognitionClaimant.FixtureAsync(h, RecognitionMode.InProcess);
        var caller = FakeRecognitionClaimant.Caller(f);
        using var wall = RecognitionWallScope.Begin(h.WallId);
        Assert.False(await caller.QueuesAsync(RecognitionKinds.Markers, CancellationToken.None));

        await f.RunnerAsync("own", capabilities: RecognitionKinds.Markers);
        Assert.True(await caller.QueuesAsync(RecognitionKinds.Markers, CancellationToken.None));
        Assert.False(await caller.QueuesAsync(RecognitionKinds.DetectHolds, CancellationToken.None));

        f.Clock.Advance(f.Runners.Queue.Options.OnlineWindow + TimeSpan.FromSeconds(1));
        Assert.False(await caller.QueuesAsync(RecognitionKinds.Markers, CancellationToken.None));
    }

    [Theory]
    [InlineData("gone")]
    [InlineData("busy")]
    public async Task InProcessMode_ABackgroundJobNoOwnRunnerWillTake_IsLeftToTheApp(string state)
    {
        using var h = new WallTestHarness();
        using var f = await FakeRecognitionClaimant.FixtureAsync(h, RecognitionMode.InProcess);
        var own = await f.RunnerAsync("own", capabilities: RecognitionKinds.Markers);
        var job = await f.EnqueueAsync(RecognitionLane.Background);
        if (state == "busy")
        {
            Assert.NotNull(await f.Queue.TryClaimAsync(own, CancellationToken.None));
            job = await f.EnqueueAsync(RecognitionLane.Background);
        }

        Assert.True(await f.Queue.OwnRunnerWillTakeAsync(job, CancellationToken.None));
        f.Clock.Advance(state == "busy" ? f.Options.OwnHeadStartBackground : f.Runners.Queue.Options.OnlineWindow + TimeSpan.FromSeconds(1));
        if (state == "busy")
        {
            await f.Runners.MarkOnlineAsync(own, f.Clock.GetUtcNow());
        }

        Assert.False(await f.Queue.OwnRunnerWillTakeAsync(job, CancellationToken.None));
    }

    /// <summary>A gym with one section, administered by the runner's owner, and the runner made on the gym's page.</summary>
    internal static async Task<(Guid Gym, Guid Section)> GymSectionAsync(WallTestHarness h, GpuRunner runner)
    {
        await using var db = h.CreateContext();
        var keeper = new User { Identifier = $"keeper-{Guid.NewGuid():N}", DisplayName = "Keeper" };
        db.Users.Add(keeper);
        var gym = new Gym { Name = "Gym", Address = "Street 1, Town", OwnerId = keeper.Id };
        db.Gyms.Add(gym);
        db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = runner.OwnerUserId!.Value, Role = GymRole.Admin });
        var section = new Wall { Name = "Section", OwnerId = keeper.Id, GymId = gym.Id, Kind = WallKind.Section, UnderMaintenance = true };
        db.Walls.Add(section);
        db.GpuRunnerGyms.Add(new GpuRunnerGym { RunnerId = runner.Id, GymId = gym.Id });
        await db.SaveChangesAsync();
        return (gym.Id, section.Id);
    }
}
