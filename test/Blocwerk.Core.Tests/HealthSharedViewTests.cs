// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Health;

namespace Blocwerk.Core.Tests;

/// <summary>What others see of somebody's training never comes from Apple Health.</summary>
public sealed class HealthSharedViewTests
{
    [Fact]
    public async Task ALongerWorkout_ChangesNeitherTheLeaderboard_NorWhatAnotherMemberSees()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var owner = w.Harness.Owner;
        var other = await MeProfileControllerTests.AddUserAsync(w.Harness, "other@test");
        var end = DateTimeOffset.UtcNow.AddHours(-2);
        var activity = new Activity { UserId = owner.Id, WallId = w.Harness.WallId, StartedAt = end.AddHours(-1), LastEventAt = end };
        await using (var db = w.Harness.CreateContext())
        {
            db.Activities.Add(activity);
            db.WallMembers.Add(new WallMember { WallId = w.Harness.WallId, UserId = other.Id });
            await db.SaveChangesAsync();
        }

        var health = new HealthTimeService(w.Harness.DbContextFactory, MeProfileControllerTests.RealCurrentUser(w.Harness, owner));
        await health.SetOptInAsync(true);
        var outcome = await health.SetTimeAsync(activity.Id, new HealthTimeSubmission(0, end.AddHours(-3), end));

        Assert.Equal(HealthTimeOutcome.Saved, outcome);
        var board = await w.Progression.GetWallLeaderboardAsync(w.Harness.WallId);
        Assert.Equal(60, board.Single(e => e.UserId == owner.Id).VolumeMinutes);
        Assert.Equal(180, Volume(await w.Progression.GetProgressionAsync()));
        w.Harness.ActingUser = other;
        Assert.Equal(60, Volume(await w.Progression.GetProgressionForUserAsync(owner.Id, 30, Enums.ProgressionGroupBy.Week)));
    }

    private static double Volume(UserProgression progression) => progression.Buckets.Sum(b => b.VolumeMinutes);
}
