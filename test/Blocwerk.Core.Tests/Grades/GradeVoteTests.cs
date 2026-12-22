// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>Who may vote on a grade, whose vote counts, and what the setters' decision does to the votes.</summary>
public sealed class GradeVoteTests
{
    [Fact]
    public async Task AVoteNeedsALog_OfThatLap_AndASettersIsRefused()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, laps: ["6B", "6C"]);
        var visitor = await h.AddMemberAsync("nolog", WallRole.Member);
        var tried = await s.ClimberAsync("tried", AttemptType.Attempt);
        var five = await s.ClimberAsync("five", AttemptType.Send, laps: 5);

        Assert.Equal(GradeVoteService.NeedsLogMessage, (await Refused(() => s.VoteAsync(visitor, "6B"))).Message);
        Assert.False((await s.BlockAsync(visitor)).CanVote);
        Assert.Equal(GradeVoteService.SetterMessage, (await Refused(() => s.VoteAsync(s.Setter, "6B"))).Message);

        // A try is enough; five laps on a boulder graded to three are lap three.
        await s.VoteAsync(tried, "6B");
        await s.VoteAsync(five, "7A", lap: 3);
        await Refused(() => s.VoteAsync(five, "7A", lap: 1));
        await Assert.ThrowsAsync<UserFacingException>(() => s.VoteAsync(five, "7A", lap: 4));
        Assert.Equal(("6B:1", "7A:1"), (await s.CountsAsync(tried), await s.CountsAsync(tried, lap: 3)));
        Assert.Equal((false, true), ((await s.BlockAsync(five)).CanVote, (await s.BlockAsync(five, lap: 3)).CanVote));
    }

    [Fact]
    public async Task ALabelThatReadsLikeTheSetGrade_IsTheSetGrade_AndAFontGradeStaysItself()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");

        Assert.Equal("6A", (await s.VoteAsync(climber, "V2")).Grade);
        Assert.False((await s.BlockAsync(climber)).Disputed);

        Assert.Equal("5+", (await s.VoteAsync(climber, "5+")).Grade);
        Assert.True((await s.BlockAsync(climber)).Disputed);
        await Assert.ThrowsAsync<UserFacingException>(() => s.VoteAsync(climber, "6Z"));
        await Assert.ThrowsAsync<UserFacingException>(() => s.VoteAsync(climber, "6A/6A+"));
    }

    [Theory]
    [InlineData("6A+", "V2", "6A")]
    [InlineData("7A", "V2", "6A")]
    [InlineData("6A", "V2", "6A")]
    [InlineData("5", "V2", "5+")]
    [InlineData(null, "V2", "5+")]
    [InlineData("6A+", "5+", "5+")]
    public async Task AVGradeThatStandsForTwo_IsTheOneNearerToTheSetGrade(string? setGrade, string label, string meant)
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, setGrade);

        Assert.Equal(meant, (await s.VoteAsync(await s.ClimberAsync("climber"), label)).Grade);
    }

    [Fact]
    public async Task Keeping_ClosesTheDispute_AndANewVoteOpensItAgain_WithAllVotes()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (anna, ben) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"));
        await s.VoteAsync(anna, "6B");
        Assert.True((await s.BlockAsync(anna)).Disputed);

        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision(null));
        Assert.False((await s.BlockAsync(anna)).Disputed);
        Assert.Equal("6A", (await s.BoulderAsync()).Grade);

        await s.VoteAsync(ben, "6A+");
        Assert.True((await s.BlockAsync(ben)).Disputed);
        Assert.Equal("6A+:1 6B:1", await s.CountsAsync(ben));

        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision(null));
        await s.VoteAsync(anna, "6B"); // the same grade again, after the decision
        Assert.True((await s.BlockAsync(anna)).Disputed);
    }

    [Fact]
    public async Task EveryChangeOfTheGrade_SettlesItsVotes_AlsoWhenItIsChangedBack()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");
        await s.VoteAsync(climber, "6B");

        h.ActingUser = s.Setter;
        await h.BoulderService.ReviseBoulderAsync(s.BoulderId, null, grade: "6A+");
        Assert.False((await s.BlockAsync(climber)).Disputed);
        h.ActingUser = s.Setter;
        await h.BoulderService.ReviseBoulderAsync(s.BoulderId, null, grade: "6A");

        Assert.False((await s.BlockAsync(climber)).Disputed);
    }

    [Fact]
    public async Task MovingALapGrade_LeavesTheOtherLapsAlone()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A", ["6B", "6C"]);
        var climber = await s.ClimberAsync("climber");
        await s.LogAsync(climber, laps: 2);
        await s.VoteAsync(climber, "6A+");
        await s.VoteAsync(climber, "6B+", lap: 2);

        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision("6B+", Lap: 2));

        var boulder = await s.BoulderAsync();
        Assert.Equal("6A", boulder.Grade);
        Assert.Equal(["6B+", "6C"], boulder.LapGrades!);
        Assert.Equal((true, false), ((await s.BlockAsync(climber)).Disputed, (await s.BlockAsync(climber, lap: 2)).Disputed));
    }

    [Fact]
    public async Task ChangingALapGradeInTheForm_SettlesThatLapOnly()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A", ["6B", "6C"]);
        var climber = await s.ClimberAsync("climber");
        await s.LogAsync(climber, laps: 2);
        await s.LogAsync(climber, laps: 3);
        await s.VoteAsync(climber, "6A+");
        await s.VoteAsync(climber, "6B+", lap: 2);
        await s.VoteAsync(climber, "7A", lap: 3);

        // The second lap changed and back, the third removed and added again.
        h.ActingUser = s.Setter;
        await h.BoulderService.ReviseBoulderAsync(s.BoulderId, null, lapGrades: ["6A+"]);
        await h.BoulderService.ReviseBoulderAsync(s.BoulderId, null, lapGrades: ["6B", "6C"]);

        var disputed = (await s.As(climber).GetAsync(s.BoulderId)).Where(b => b.Disputed).Select(b => b.Lap);
        Assert.Equal(1, Assert.Single(disputed));
    }

    [Fact]
    public async Task AnInBetweenGrade_IsAVoteOnlyWhereTheWallAllowsIt()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");
        await Assert.ThrowsAsync<UserFacingException>(() => s.VoteAsync(climber, "6A/6A+"));
        Assert.Equal("6A+", (await s.BlockAsync(climber)).Above?.Grade);

        await using (var db = h.CreateContext())
        {
            await db.Walls.ExecuteUpdateAsync(w => w.SetProperty(x => x.AllowInBetweenGrades, true));
        }

        await s.VoteAsync(climber, "6A/6A+");
        var block = await s.BlockAsync(climber);
        Assert.Equal((true, "6A/6A+", "6A/6A+"), (block.Disputed, block.Mine?.Grade, block.Above?.Grade));
    }

    [Theory]
    [InlineData("hidden", 0)]
    [InlineData("suspended", 0)]
    [InlineData("deleted", 0)]
    [InlineData("setter", 0)]
    [InlineData("log deleted", 0)]
    [InlineData("left", 1)]
    [InlineData("old proposal", 1)]
    public async Task WhoseVoteCounts(string who, int counted)
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (voter, reader) = (await s.ClimberAsync("voter"), await s.ClimberAsync("reader"));
        await s.VoteAsync(voter, "6B");
        await using (var db = h.CreateContext())
        {
            await ChangeAsync(h, db, s, voter, who);
        }

        var block = await s.BlockAsync(reader);
        Assert.Equal((counted == 1, counted), (block.Disputed, block.Votes.Sum(v => v.Count)));
        Assert.Equal(counted == 1 ? 6165 : 6000, (await s.PointsAsync(reader)).Score);
        if (who == "hidden")
        {
            Assert.False((await s.BlockAsync(voter)).Disputed); // for themselves neither
        }
    }

    [Fact]
    public async Task WhatWasSeen_MustStillBeSo()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (anna, ben) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"));
        Assert.Equal(GradeVoteService.ChangedMessage, (await Refused(() => s.As(anna).CastAsync(s.BoulderId, 1, "6B", new GradeSeen("5+")))).Message);
        await s.As(anna).CastAsync(s.BoulderId, 1, "6B", new GradeSeen("6A"));

        var seen = new GradeSeen("6A", new Dictionary<string, int> { ["6B"] = 1 });
        await s.VoteAsync(ben, "6B");
        await Refused(() => s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision("6B", Seen: seen)));
        Assert.Equal("6A", (await s.BoulderAsync()).Grade);

        await s.As(s.Setter).DecideAsync(s.BoulderId, new GradeDecision("6B", Seen: seen with { Votes = new Dictionary<string, int> { ["6B"] = 2 } }));
        Assert.Equal("6B", (await s.BoulderAsync()).Grade);
    }

    [Fact]
    public async Task AVoteTakenBack_IsGone_AndNobodyOffTheWallReadsAny()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");
        await s.VoteAsync(climber, "6B");
        Assert.Equal("6B", (await s.BlockAsync(climber)).Mine?.Grade);

        await s.As(climber).WithdrawAsync(s.BoulderId, 1);
        await s.As(climber).WithdrawAsync(s.BoulderId, 1);
        Assert.Equal((null, false), ((await s.BlockAsync(climber)).Mine, (await s.BlockAsync(climber)).Disputed));

        await using var db = h.CreateContext();
        var outsider = new User { Identifier = "outsider", DisplayName = "Outsider" };
        db.Users.Add(outsider);
        await db.SaveChangesAsync();
        Assert.Empty(await s.As(outsider).GetAsync(s.BoulderId));
    }

    private static async Task ChangeAsync(WallTestHarness h, Data.BlocwerkDbContext db, GradeVoteScenario s, User voter, string who)
    {
        var user = db.Users.Where(u => u.Id == voter.Id);
        var logs = db.Attempts.Where(a => a.UserId == voter.Id);
        switch (who)
        {
            case "hidden":
                h.DbContextFactory.HiddenAccountIds = [voter.Id];
                ((TestRootDbContextFactory)h.RootContextFactory).HiddenAccountIds = [voter.Id];
                break;
            case "suspended":
                await user.ExecuteUpdateAsync(u => u.SetProperty(x => x.SuspendedAt, DateTimeOffset.UtcNow));
                break;
            case "deleted":
                await user.ExecuteUpdateAsync(u => u.SetProperty(x => x.DeletedAt, DateTimeOffset.UtcNow));
                break;
            case "setter":
                db.BoulderSetters.Add(new BoulderSetter { BoulderId = s.BoulderId, UserId = voter.Id });
                await db.SaveChangesAsync();
                break;
            case "left":
                await db.WallMembers.Where(m => m.UserId == voter.Id).ExecuteDeleteAsync();
                break;
            case "old proposal":
                await db.GradeVotes.ExecuteUpdateAsync(v => v.SetProperty(x => x.FromProposal, true));
                await logs.ExecuteDeleteAsync();
                break;
            default:
                await logs.ExecuteDeleteAsync();
                break;
        }
    }

    private static Task<InvalidOperationException> Refused(Func<Task> action) => Assert.ThrowsAsync<InvalidOperationException>(action);
}
