// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>A boulder set by a plain member, on a wall whose owner is its only admin, and climbers who logged it.</summary>
internal sealed record GradeVoteScenario(WallTestHarness Harness, Guid BoulderId, User Setter)
{
    public static async Task<GradeVoteScenario> SeedAsync(WallTestHarness h, string? grade = "6A", List<string>? laps = null)
    {
        var holds = await h.SeedWallAsync(holdCount: 1);
        var setter = await h.AddMemberAsync("setter", WallRole.Member);
        h.ActingUser = setter;
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Slab King", grade, [new BoulderHoldInput(holds[0].Id)]);
        await using var db = h.CreateContext();
        (await db.Boulders.SingleAsync(b => b.Id == boulder.Id)).LapGrades = laps;
        await db.SaveChangesAsync();
        return new GradeVoteScenario(h, boulder.Id, setter);
    }

    /// <summary>A member with one log entry on the boulder.</summary>
    public async Task<User> ClimberAsync(string name, AttemptType type = AttemptType.Send, int? laps = null)
    {
        var climber = await Harness.AddMemberAsync(name, WallRole.Member);
        await LogAsync(climber, type, laps);
        return climber;
    }

    public async Task LogAsync(User user, AttemptType type = AttemptType.Send, int? laps = null)
    {
        await using var db = Harness.CreateContext();
        db.Attempts.Add(new Attempt { BoulderId = BoulderId, UserId = user.Id, Type = type, Laps = laps });
        await db.SaveChangesAsync();
    }

    public GradeVoteService As(User user, IPushNotificationService? push = null)
    {
        Harness.ActingUser = user;
        return new GradeVoteService(Harness.DbContextFactory, Harness.CurrentUser, NullLogger.Instance, push);
    }

    public GradeDisputeThreadService Discussions(User user)
    {
        Harness.ActingUser = user;
        return new GradeDisputeThreadService(Harness.DbContextFactory, Harness.CurrentUser, NullLogger<GradeDisputeThreadService>.Instance);
    }

    public Task<GradeVote> VoteAsync(User user, string grade, int lap = 1) => As(user).CastAsync(BoulderId, lap, grade, seen: null);

    public async Task<GradeVoteBlock> BlockAsync(User user, int lap = 1) => (await As(user).GetAsync(BoulderId)).Single(b => b.Lap == lap);

    /// <summary>The counts as "6B:2 6C:1", as <paramref name="user"/> reads them.</summary>
    public async Task<string> CountsAsync(User user, int lap = 1) =>
        string.Join(' ', (await BlockAsync(user, lap)).Votes.Select(v => $"{v.Grade}:{v.Count}"));

    public async Task<Boulder> BoulderAsync()
    {
        await using var db = Harness.CreateContext();
        return await db.Boulders.AsNoTracking().SingleAsync(b => b.Id == BoulderId);
    }

    /// <summary>The points of <paramref name="user"/> on the wall's leaderboard, and their hardest grade.</summary>
    public async Task<(int Score, string? Hardest)> PointsAsync(User user)
    {
        Harness.ActingUser = Harness.Owner;
        var progression = new ProgressionService(Harness.DbContextFactory, Harness.CurrentUser, Harness.WallService, NullLogger<ProgressionService>.Instance);
        var entry = (await progression.GetWallLeaderboardAsync(Harness.WallId)).Single(e => e.UserId == user.Id);
        return (entry.Score, entry.HardestSendGrade);
    }
}
