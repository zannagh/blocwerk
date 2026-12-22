// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Demo;
using Blocwerk.Web.Components.Pages.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Circuits: a boulder with a grade per number of laps (one lap 5, two 6A, three 6B here). A log entry counts at the
/// grade of its laps, everywhere a grade is scored or shown, and an entry without laps counts as one lap.
/// </summary>
public sealed class BoulderLapsTests
{
    private static readonly List<string> TwoAndThreeLaps = ["6A", "6B"];

    [Theory]
    [InlineData(null, "5")]
    [InlineData(1, "5")]
    [InlineData(2, "6A")]
    [InlineData(3, "6B")]
    [InlineData(7, "6B")]
    public void LapsCountAtTheirGrade_AndMoreThanGradedAtTheLastOne(int? laps, string grade)
    {
        Assert.Equal(grade, LapGrades.GradeFor("5", TwoAndThreeLaps, laps));
        Assert.Equal("5", LapGrades.GradeFor("5", null, laps));
        Assert.Equal("5", LapGrades.GradeFor("5", [], laps));
    }

    [Fact]
    public void TheEntryWithTheHighestScoreCounts_NotTheBestType()
    {
        var circuit = NewBoulder(Guid.NewGuid(), TwoAndThreeLaps);

        var best = BestAttempt.Of([Entry(circuit, AttemptType.Flash, 1), Entry(circuit, AttemptType.Send, 3), Entry(circuit, AttemptType.Attempt)]);

        Assert.Equal(new BestAttempt(AttemptType.Send, "6B", 3, GradeScoring.GetScore("6B", false)), best);
    }

    [Theory]
    [InlineData("6A")]
    [InlineData(null)]
    [InlineData("project")]
    public void WithoutLapGrades_TheBestTypeCountsAtTheBouldersGrade_AsBefore(string? grade)
    {
        var boulder = NewBoulder(Guid.NewGuid(), null);
        boulder.Grade = grade;

        var flashed = BestAttempt.Of([Entry(boulder, AttemptType.Attempt), Entry(boulder, AttemptType.Send), Entry(boulder, AttemptType.Flash)]);
        var tried = BestAttempt.Of([Entry(boulder, AttemptType.Attempt)]);

        Assert.Equal(new BestAttempt(AttemptType.Flash, grade, null, GradeScoring.GetScore(grade, true)), flashed);
        Assert.Equal(new BestAttempt(AttemptType.Attempt, grade, null, 0), tried);
    }

    [Fact]
    public async Task LoggedLaps_AreKept_AndAnotherNumberOfLapsIsNoDoubleTap()
    {
        using var h = new WallTestHarness();
        var circuit = await SeedAsync(h, TwoAndThreeLaps);
        var now = DateTimeOffset.UtcNow;

        var two = await h.AttemptService.LogAttemptAsync(circuit, AttemptType.Send, timestamp: now, laps: 2);
        var again = await h.AttemptService.LogAttemptAsync(circuit, AttemptType.Send, timestamp: now.AddSeconds(5), laps: 2);
        var three = await h.AttemptService.LogAttemptAsync(circuit, AttemptType.Send, timestamp: now.AddSeconds(10), laps: 3);
        var one = await h.AttemptService.LogAttemptAsync(circuit, AttemptType.Send, timestamp: now.AddSeconds(15), laps: 1);
        var unstated = await h.AttemptService.LogAttemptAsync(circuit, AttemptType.Send, timestamp: now.AddSeconds(20));

        Assert.Equal((two.Id, one.Id), (again.Id, unstated.Id));
        await using var db = h.CreateContext();
        Assert.Equal([1, 2, 3], (await db.Attempts.Select(a => a.Laps).ToListAsync()).Order());
        Assert.Equal(3, three.Laps);
    }

    [Fact]
    public async Task LapsThatMeanNothing_AreLeftOut_AndImpossibleOnesRefused()
    {
        using var h = new WallTestHarness();
        var circuit = await SeedAsync(h, TwoAndThreeLaps);
        var plain = await VisitFixture.SeedBoulderAsync(h, h.WallId);

        Assert.Null((await h.AttemptService.LogAttemptAsync(plain, AttemptType.Send, laps: 2)).Laps);
        Assert.Null((await h.AttemptService.LogAttemptAsync(circuit, AttemptType.Attempt, laps: 2)).Laps);
        foreach (var laps in new[] { 0, -1, LapGrades.MaxLoggedLaps + 1 })
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => h.AttemptService.LogAttemptAsync(circuit, AttemptType.Send, laps: laps));
        }
    }

    [Fact]
    public async Task TheDay_TheLeaderboard_AndTheSession_ShowTheGradeOfTheLaps()
    {
        using var h = new WallTestHarness();
        var circuit = await SeedAsync(h, TwoAndThreeLaps);
        await h.AttemptService.LogAttemptAsync(circuit, AttemptType.Flash, laps: 1);
        var entry = await h.AttemptService.LogAttemptAsync(circuit, AttemptType.Send, laps: 3);
        var progression = new ProgressionService(h.DbContextFactory, h.CurrentUser, h.WallService, NullLogger<ProgressionService>.Instance);
        var score = GradeScoring.GetScore("6B", false);

        var day = Assert.Single((await progression.GetDaySummaryAsync(DateOnly.FromDateTime(entry.Timestamp.UtcDateTime))).Boulders);
        var activity = Assert.Single((await progression.GetActivityAsync(entry.ActivityId!.Value))!.Boulders);
        var row = Assert.Single(await progression.GetWallLeaderboardAsync(h.WallId), e => e.UserId == h.Owner.Id);
        var session = Assert.Single(SessionLoggedBoulder.From(await h.AttemptService.GetMyAttemptsAsync(h.WallId), DateTimeOffset.MinValue));

        Assert.Equal(("6B", AttemptType.Send, 2, 3), (day.Grade, day.BestResult, day.AttemptCount, day.Laps));
        Assert.Equal(day, activity);

        // One circuit is one climb: its best entry alone makes the score.
        Assert.Equal(("6B", score, score), (row.HardestSendGrade, row.HardestSendScore, row.Score));
        Assert.Equal(("6B", AttemptType.Send, 2), (session.Grade, session.Best, session.Tries));
    }

    [Fact]
    public async Task TheDemoCopy_TakesTheLapGradesAndTheLaps()
    {
        using var h = new WallTestHarness();
        var seeded = await DemoSourceScenario.SeedAsync(h);
        await using (var db = h.CreateContext())
        {
            (await db.Boulders.SingleAsync(b => b.Id == seeded.Published)).LapGrades = TwoAndThreeLaps;
            (await db.Attempts.FirstAsync(a => a.BoulderId == seeded.Published && a.Notes != null)).Laps = 3;
            await db.SaveChangesAsync();
        }

        var copy = await DemoSourceScenario.CopyAsync(h);

        await using var read = h.CreateContext();
        var main = await read.Boulders.SingleAsync(b => b.WallId == copy.WallId && b.Name == "Crimp line");
        Assert.Equal(TwoAndThreeLaps, main.LapGrades);
        Assert.Equal(3, (await read.Attempts.SingleAsync(a => a.BoulderId == main.Id && a.Type == AttemptType.Send)).Laps);
    }

    private static Attempt Entry(Boulder boulder, AttemptType type, int? laps = null) =>
        new() { BoulderId = boulder.Id, Boulder = boulder, Type = type, Laps = laps };

    private static Boulder NewBoulder(Guid wallId, List<string>? lapGrades) =>
        new() { WallId = wallId, Name = "Round the wall", Grade = "5", LapGrades = lapGrades };

    private static async Task<Guid> SeedAsync(WallTestHarness h, List<string> lapGrades)
    {
        await h.SeedWallAsync(holdCount: 0);
        await using var db = h.CreateContext();
        var boulder = NewBoulder(h.WallId, lapGrades);
        boulder.CreatedByUserId = h.Owner.Id;
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }
}
