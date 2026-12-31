// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A deleted gym takes its votes and roles with it, and no climber's rating moves.</summary>
public sealed class GymRemovalRatingTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task TheRating_IsTheSameAfterTheDelete(bool decided, bool laps)
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        var voter = await GymKit.AccountAsync(h, "voter");
        await using (var db = h.CreateContext())
        {
            var boulder = await db.Boulders.SingleAsync(b => b.Id == w.Gym.BoulderId);
            boulder.LapGrades = laps ? ["6C"] : null;
            await db.Attempts.ExecuteDeleteAsync();
            var (lap, set) = laps ? (2, "6C") : (1, "6B+");

            // The climber flashed it, the voter sent it. The moderator set it: their vote counts for nothing, also
            // once their role is gone with the gym.
            foreach (var (user, type, grade) in new[] { (w.Climber, AttemptType.Flash, "7A"), (voter, AttemptType.Send, "7A+"), (w.Gym.Moderator, AttemptType.Send, "8A") })
            {
                db.Attempts.Add(new Attempt { BoulderId = boulder.Id, UserId = user.Id, Type = type, Laps = lap, Timestamp = DateTimeOffset.UtcNow.AddDays(-1) });
                db.GradeVotes.Add(new GradeVote { BoulderId = boulder.Id, UserId = user.Id, Lap = lap, Grade = grade, Against = set, Settled = decided });
            }

            await db.SaveChangesAsync();
        }

        var before = await RatingsAsync(h, w.Climber, voter, w.Gym.Moderator);

        await w.RemoveAsync(h);

        Assert.Equal(before, await RatingsAsync(h, w.Climber, voter, w.Gym.Moderator));
        await using var after = h.CreateContext();
        Assert.Equal(0, await after.GradeVotes.IgnoreQueryFilters().CountAsync());
    }

    private static async Task<string> RatingsAsync(WallTestHarness h, params User[] people)
    {
        var all = new List<object>();
        foreach (var person in people)
        {
            var current = Substitute.For<ICurrentUserService>();
            current.GetCurrentUserAsync().Returns(person);
            var service = new ProgressionService(h.DbContextFactory, current, Substitute.For<IWallService>(), NullLogger<ProgressionService>.Instance);
            var progression = await service.GetProgressionAsync();
            all.Add(new { progression.BoulderScore, progression.BoulderGrade, progression.Buckets });
        }

        return JsonSerializer.Serialize(all);
    }
}
