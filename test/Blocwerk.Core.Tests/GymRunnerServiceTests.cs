// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>Who may put a runner on a gym: its admins only; the runner then serves the gym's walls.</summary>
public class GymRunnerServiceTests
{
    [Fact]
    public async Task AGymAdmin_MakesARunner_ThatServesTheGymsSections_AndShowsOnTheirPage()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (gym, section) = await GymAsync(h, GymRole.Admin);
        var service = Service(h, f);

        var created = await service.CreateForGymAsync(gym, "Gym PC");

        Assert.Equal("Gym PC", (await service.ListForGymAsync(gym)).Single().Name);
        await using var db = h.CreateContext();
        Assert.True(await f.Queue.Assignments(db).AnyAsync(a => a.WallId == section && a.RunnerId == created.Runner.Id));

        // A spray wall of the gym has its own runner page; the gym's runner shows there as serving it.
        (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId)).GymId = gym;
        await db.SaveChangesAsync();
        var onWall = (await service.ListForWallAsync(h.WallId)).Single();
        Assert.Equal((created.Runner.Id, true), (onWall.Id, onWall.ServesThisWall));
    }

    [Theory]
    [InlineData(GymRole.Moderator)]
    [InlineData(null)]
    public async Task NobodyElse_CanAttachARunnerToAGym_OrSeeItsRunners(GymRole? role)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (gym, _) = await GymAsync(h, role);
        var service = Service(h, f);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreateForGymAsync(gym, "Mine"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ListForGymAsync(gym));

        await using var db = h.CreateContext();
        Assert.Empty(db.GpuRunnerGyms);
    }

    [Fact]
    public async Task AnotherAdminOfTheGym_TakesTheRunnerOff_AndItsJobGoesBack()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var runner = await f.RunnerAsync("theirs", walls: [await f.Runners.AddWallAsync("another")]);
        var (gym, section) = await OwnRunnerFirstTests.GymSectionAsync(h, runner);
        await HandToSomebodyElseAsync(h, runner);
        await JoinAsync(h, gym, GymRole.Admin);
        var job = await f.EnqueueAsync(RecognitionLane.Interactive, wallId: section);
        Assert.NotNull(await f.Queue.TryClaimAsync(runner, CancellationToken.None));

        await Service(h, f.Runners, f.Queue).RemoveFromGymAsync(gym, runner.Id);

        Assert.Equal(GpuJobStatus.Queued, (await f.RowAsync(job.Id)).Status);
        Assert.Null(await f.Queue.TryClaimAsync(runner, CancellationToken.None));
        await using var db = h.CreateContext();
        Assert.Empty(db.GpuRunnerGyms);
        Assert.Null(await db.GpuRunners.Where(r => r.Id == runner.Id).Select(r => r.RevokedAt).SingleAsync());
    }

    [Theory]
    [InlineData(GymRole.Moderator)]
    [InlineData(null)]
    public async Task SomebodyWhoIsNoAdmin_CannotTakeARunnerOff(GymRole? role)
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var runner = await f.RunnerAsync("theirs", walls: [await f.Runners.AddWallAsync("another")]);
        var (gym, _) = await OwnRunnerFirstTests.GymSectionAsync(h, runner);
        await HandToSomebodyElseAsync(h, runner);
        if (role is { } held)
        {
            await JoinAsync(h, gym, held);
        }

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(h, f.Runners, f.Queue).RemoveFromGymAsync(gym, runner.Id));
    }

    [Fact]
    public async Task AnOwnerDemotedDuringAJob_LosesTheLink_AndTheJob()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var runner = await f.RunnerAsync("theirs", walls: [await f.Runners.AddWallAsync("another")]);
        var (gym, section) = await OwnRunnerFirstTests.GymSectionAsync(h, runner);
        var job = await f.EnqueueAsync(RecognitionLane.Interactive, wallId: section);
        Assert.NotNull(await f.Queue.TryClaimAsync(runner, CancellationToken.None));

        await using (var db = h.CreateContext())
        {
            await db.GymMembers.IgnoreQueryFilters().Where(m => m.GymId == gym)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, GymRole.Moderator));
            await GymRunnerLinks.DropOrphanedAsync(db, gym, CancellationToken.None);
            Assert.Empty(db.GpuRunnerGyms);
        }

        Assert.Equal(RunnerJobOutcome.Gone, (await f.Queue.InputForRunnerAsync(runner, job.Id, CancellationToken.None)).Outcome);
    }

    /// <summary>The runner and its owner's place in the gym go to another account; the harness owner keeps acting.</summary>
    private static async Task HandToSomebodyElseAsync(WallTestHarness h, GpuRunner runner)
    {
        await using var db = h.CreateContext();
        var other = new User { Identifier = $"other-{Guid.NewGuid():N}", DisplayName = "Other" };
        db.Users.Add(other);
        await db.SaveChangesAsync();
        await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.OwnerUserId, other.Id));
        await db.GymMembers.IgnoreQueryFilters().Where(m => m.UserId == h.Owner.Id).ExecuteUpdateAsync(s => s.SetProperty(m => m.UserId, other.Id));
    }

    private static async Task JoinAsync(WallTestHarness h, Guid gym, GymRole role)
    {
        await using var db = h.CreateContext();
        db.GymMembers.Add(new GymMember { GymId = gym, UserId = h.Owner.Id, Role = role });
        await db.SaveChangesAsync();
    }

    private static GpuRunnerService Service(WallTestHarness h, RunnerFixture f, RecognitionQueue recognition) =>
        new(h.DbContextFactory, h.CurrentUser, f.Queue, recognition, NullLogger<GpuRunnerService>.Instance, null);

    private static GpuRunnerService Service(WallTestHarness h, RunnerFixture f) =>
        new(h.DbContextFactory, h.CurrentUser, f.Queue, f.NewRecognitionQueue(), NullLogger<GpuRunnerService>.Instance, null);

    /// <summary>A gym of someone else with one section, where the acting person has <paramref name="role"/> (or none).</summary>
    private static async Task<(Guid Gym, Guid Section)> GymAsync(WallTestHarness h, GymRole? role)
    {
        await using var db = h.CreateContext();
        var keeper = new User { Identifier = $"keeper-{Guid.NewGuid():N}", DisplayName = "Keeper" };
        db.Users.Add(keeper);
        var gym = new Gym { Name = "Gym", Address = "Street 1, Town", OwnerId = keeper.Id };
        db.Gyms.Add(gym);
        if (role is { } held)
        {
            db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = h.Owner.Id, Role = held });
        }

        var section = new Wall { Name = "Section", OwnerId = keeper.Id, GymId = gym.Id, Kind = WallKind.Section, UnderMaintenance = true };
        db.Walls.Add(section);
        await db.SaveChangesAsync();
        return (gym.Id, section.Id);
    }
}
