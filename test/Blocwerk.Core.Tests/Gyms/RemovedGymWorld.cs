// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A gym with a logged and an unlogged boulder, a climb by grade, a session and a climber's own wall in it.</summary>
internal sealed record RemovedGymWorld(SectionWorld Gym, User Climber, User Admin, Guid Unlogged, Guid WallId, Guid ActivityId)
{
    public static async Task<RemovedGymWorld> CreateAsync(WallTestHarness h)
    {
        var gym = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var admin = await GymKit.AccountAsync(h, "root", appAdmin: true);
        var unlogged = await SectionKit.BoulderAsync(h, gym);
        var at = DateTimeOffset.UtcNow.AddDays(-2);
        var activity = new Activity { UserId = climber.Id, StartedAt = at, LastEventAt = at };
        var wall = new Wall { Name = "Garage", OwnerId = climber.Id, GymId = gym.GymId };
        await using var db = h.CreateContext();
        var boulder = db.Boulders.Single(b => b.Id == gym.BoulderId);
        (boulder.Grade, boulder.CustomRule) = ("6B+", "No heel hooks");
        db.Activities.Add(activity);
        db.Walls.Add(wall);
        db.Attempts.Add(new Attempt { BoulderId = gym.BoulderId, UserId = climber.Id, Type = AttemptType.Send, Timestamp = at, ActivityId = activity.Id });
        db.GymAscents.Add(new GymAscent { UserId = climber.Id, GymId = gym.GymId, Grade = "6A", Type = AttemptType.Flash, LoggedAt = at, ActivityId = activity.Id });
        db.ClimbingSessions.Add(new ClimbingSession { UserId = climber.Id, GymId = gym.GymId, StartedAt = at, EndedAt = at.AddHours(1), ActivityId = activity.Id });
        db.BoulderComments.Add(new BoulderComment { BoulderId = gym.BoulderId, UserId = gym.Moderator.Id, Text = "Watch the crimp" });
        db.BoulderFavorites.Add(new BoulderFavorite { BoulderId = gym.BoulderId, UserId = climber.Id });
        await db.SaveChangesAsync();
        return new RemovedGymWorld(gym, climber, admin, unlogged, wall.Id, activity.Id);
    }

    public async Task RemoveAsync(WallTestHarness h, bool removeNames = false)
    {
        var service = GymKit.ServiceAs(h, Admin);
        await service.SetHiddenAsync(Gym.GymId, true);
        await service.DeleteAsync(Gym.GymId, "Blockhaus", removeNames: removeNames);
    }
}
