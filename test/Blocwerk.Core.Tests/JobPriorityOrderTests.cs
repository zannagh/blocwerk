// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Jobs.Priority;
using Blocwerk.Core.Recognition;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The order of the two job queues: a job is sorted by its creation time minus its priority times a step. The priority is the
/// highest of who asked and the owner of the wall or its gym, written when the job is made.
/// </summary>
public class JobPriorityOrderTests
{
    [Theory]
    [InlineData(IdentityRole.Admin, null, 5)]
    [InlineData(IdentityRole.User, null, 0)]
    [InlineData(IdentityRole.Admin, 0, 0)]
    [InlineData(IdentityRole.User, 3, 3)]
    public void UnsetPriority_IsFiveForAdministratorsAndZeroForEverybodyElse(IdentityRole role, int? stored, int expected) =>
        Assert.Equal(expected, JobPriority.Effective(role, stored));

    [Fact]
    public async Task Job_TakesTheHigherOfRequesterAndWallOwner()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var admin = await AddUserAsync(h, IdentityRole.Admin, null);
        await SetPriorityAsync(h, h.Owner.Id, 2);

        var own = await f.EnqueueAsync(RecognitionLane.Background);
        var asked = await f.EnqueueAsync(RecognitionLane.Background, requestedBy: admin);

        Assert.Equal(own.CreatedAt - (2 * f.Options.PriorityStep), own.SortAt);
        Assert.Equal(asked.CreatedAt - (5 * f.Options.PriorityStep), asked.SortAt);
    }

    [Fact]
    public async Task Job_OnAGymWall_TakesTheGymOwnersPriority()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var gymOwner = await AddUserAsync(h, IdentityRole.User, 4);
        await using (var db = h.CreateContext())
        {
            var gym = new Gym { Name = "Gym", Address = "Street 1, Town", OwnerId = gymOwner };
            db.Gyms.Add(gym);
            (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId)).GymId = gym.Id;
            await db.SaveChangesAsync();
        }

        var job = await f.EnqueueAsync(RecognitionLane.Background);

        Assert.Equal(job.CreatedAt - (4 * f.Options.PriorityStep), job.SortAt);
    }

    [Theory]
    [InlineData(149, true)]
    [InlineData(151, false)]
    public async Task HighPriority_PassesOnlyJobsYoungerThanPriorityTimesStep(int minutesOlder, bool passes)
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var pod = await f.RunnerAsync("pod");
        var admin = await AddUserAsync(h, IdentityRole.Admin, null);
        var low = await f.EnqueueAsync(RecognitionLane.Background);
        f.Clock.Advance(TimeSpan.FromMinutes(minutesOlder) - TimeSpan.FromSeconds(1));
        var high = await f.EnqueueAsync(RecognitionLane.Background, requestedBy: admin);

        var first = await f.Queue.TryClaimAsync(pod, CancellationToken.None);

        Assert.Equal(passes ? high.Id : low.Id, first?.Id);
    }

    [Fact]
    public async Task APersonAtTheScreen_ComesBeforeBackgroundWorkOfHigherPriority()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var pod = await f.RunnerAsync("pod");
        var admin = await AddUserAsync(h, IdentityRole.Admin, null);
        await f.EnqueueAsync(RecognitionLane.Background, requestedBy: admin);
        var waiting = await f.EnqueueAsync(RecognitionLane.Interactive);

        Assert.Equal(waiting.Id, (await f.Queue.TryClaimAsync(pod, CancellationToken.None))?.Id);
    }

    [Fact]
    public async Task ALaterPriorityChange_CountsForNewJobsOnly()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var before = await f.EnqueueAsync(RecognitionLane.Background);
        await SetPriorityAsync(h, h.Owner.Id, 5);
        var after = await f.EnqueueAsync(RecognitionLane.Background);

        Assert.Equal(before.CreatedAt, (await f.RowAsync(before.Id)).SortAt);
        Assert.Equal(after.CreatedAt - (5 * f.Options.PriorityStep), after.SortAt);
    }

    [Theory]
    [InlineData(29, true)]
    [InlineData(31, false)]
    public async Task SplatJobs_UseTheSixHourStep(int hoursOlder, bool passes)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, _) = await f.AddRunnerAsync("own", walls: [h.WallId]);
        await SetPriorityAsync(h, h.Owner.Id, 0);
        var low = await f.AddJobAsync(h.WallId);
        f.Clock.Advance(TimeSpan.FromHours(hoursOlder));
        await SetPriorityAsync(h, h.Owner.Id, 5);
        var high = await f.AddJobAsync(h.WallId);
        await f.MarkOnlineAsync(runner, f.Clock.GetUtcNow());

        var first = await f.Queue.TryClaimAsync(runner, "max", CancellationToken.None);

        Assert.Equal(passes ? high.Id : low.Id, first?.Id);
    }

    internal static async Task<Guid> AddUserAsync(WallTestHarness h, IdentityRole role, int? priority)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = $"p-{Guid.NewGuid():N}", DisplayName = "Person", Role = role, JobPriority = priority };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    internal static async Task SetPriorityAsync(WallTestHarness h, Guid userId, int? priority)
    {
        await using var db = h.CreateContext();
        await db.Users.IgnoreQueryFilters().Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.JobPriority, priority));
    }
}
