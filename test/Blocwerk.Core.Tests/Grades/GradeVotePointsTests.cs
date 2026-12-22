// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>What a disputed climb counts: the average while nobody has decided, and the set grade still chooses.</summary>
public sealed class GradeVotePointsTests
{
    [Fact]
    public async Task ADisputedClimb_CountsTheAverage_UntilTheSettersDecide()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (sent, flashed) = (await s.ClimberAsync("sent"), await s.ClimberAsync("flashed", AttemptType.Flash));
        Assert.Equal(6000, (await s.PointsAsync(sent)).Score);

        await s.VoteAsync(sent, "7A"); // counts as 6B, two grades up
        Assert.Equal((6165, "6A"), await s.PointsAsync(sent));
        Assert.Equal(6165 + Helpers.GradeScoring.FlashBonus, (await s.PointsAsync(flashed)).Score);

        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision(null));
        Assert.Equal(6000, (await s.PointsAsync(sent)).Score);
    }

    [Fact]
    public async Task OnACircuit_TheVotesOfTheBestLapApply_AndTheSetGradesChooseIt()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A", ["6A+"]);
        var climber = await s.ClimberAsync("climber", laps: 1);
        await s.LogAsync(climber, laps: 2);

        // One lap would count more than two now (6165 to 6165 and above), and still the two laps are the best.
        await s.VoteAsync(climber, "7A", lap: 1);
        Assert.Equal((Helpers.GradeScoring.GetScore("6A+", false), "6A+"), await s.PointsAsync(climber));

        await s.VoteAsync(climber, "6B", lap: 2);
        Assert.Equal(Helpers.DisputedGrade.GetScore("6A+", ["6B"], false), (await s.PointsAsync(climber)).Score);
    }

    [Fact]
    public async Task WithoutASetGrade_VotesGiveNoPoints_AndMovingGivesTheGrade()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, grade: null);
        var climber = await s.ClimberAsync("climber");
        await s.VoteAsync(climber, "6B");

        var block = await s.BlockAsync(climber);
        Assert.Equal((null, false, "6B:1"), (block.SetGrade, block.Disputed, await s.CountsAsync(climber)));
        Assert.Equal(0, (await s.PointsAsync(climber)).Score);

        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision("6B"));
        Assert.Equal(6330, (await s.PointsAsync(climber)).Score);
    }

    [Fact]
    public async Task ThePersonalCurve_CountsTheAverageToo()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");
        await s.VoteAsync(climber, "6B");

        await using var db = h.CreateContext();
        var attempts = await db.Attempts.Include(a => a.Boulder).Where(a => a.UserId == climber.Id).ToListAsync();
        var disputes = await GradeDisputes.LoadAsync(db, attempts);

        Assert.Equal(6165, disputes.Points(attempts[0].Boulder, Helpers.BestAttempt.Of(attempts)));
    }

    [Fact]
    public async Task TheVisitorsBoard_KeepsTheSetGradesPoints_SoAVoteOfTodayMovesNothing()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");
        await using var db = h.CreateContext();
        (await db.Attempts.SingleAsync()).Timestamp = DateTimeOffset.UtcNow.AddDays(-2);
        await db.SaveChangesAsync();

        await s.VoteAsync(climber, "6B");

        var row = Assert.Single(await ProgressionService.VisitorBoardAsync(db, h.WallId, [climber.Id], default));
        Assert.Equal((6000, 6165), (row.Score, (await s.PointsAsync(climber)).Score));
    }
}
