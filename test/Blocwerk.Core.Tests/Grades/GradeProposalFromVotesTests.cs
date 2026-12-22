// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>The grade proposal that older apps read and answer, made from the votes.</summary>
public sealed class GradeProposalFromVotesTests
{
    [Fact]
    public async Task ItIsTheGradeWithTheMostVotes_ThenTheNearest_AndNamesNobodyElse()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (anna, ben, cora) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"), await s.ClimberAsync("cora"));
        await s.VoteAsync(anna, "7A");
        await s.VoteAsync(ben, "6A+");
        var nearest = await ProposalAsync(h, anna, s.BoulderId);
        Assert.Equal(("6A+", Guid.Empty, BoulderService.AnonymousClimber), (nearest!.ProposedGrade, nearest.ProposedByUserId, nearest.ProposedBy.Name));

        await s.VoteAsync(cora, "7A");
        var most = await ProposalAsync(h, cora, s.BoulderId);
        Assert.Equal(("7A", cora.Id), (most!.ProposedGrade, most.ProposedByUserId));
    }

    [Fact]
    public async Task ASecondVoteForTheSameGrade_KeepsTheIdAnOpenScreenHas()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var (anna, ben) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"));
        await s.VoteAsync(anna, "6B");
        var seen = await ProposalAsync(h, s.Setter, s.BoulderId);
        await s.VoteAsync(ben, "6B");

        Assert.Equal(seen!.Id, (await ProposalAsync(h, s.Setter, s.BoulderId))!.Id);
        await h.BoulderService.AcceptGradeProposalAsync(seen.Id, "6B");
        Assert.Equal("6B", (await s.BoulderAsync()).Grade);
        Assert.Null(await h.BoulderService.GetActiveProposalAsync(s.BoulderId));
    }

    [Fact]
    public async Task TheOnlyAdmin_TakesTheirOwnProposalBack_WhenNoSetterIsLeft_AndNobodyElses()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        await using (var db = h.CreateContext())
        {
            await db.WallMembers.Where(m => m.UserId == s.Setter.Id).ExecuteDeleteAsync();
        }

        await s.LogAsync(h.Owner);
        await s.VoteAsync(h.Owner, "7A");
        var own = await ProposalAsync(h, h.Owner, s.BoulderId);
        Assert.False(await h.BoulderService.CanDecideGradeAsync(s.BoulderId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.BoulderService.AcceptGradeProposalAsync(own!.Id));

        await h.BoulderService.RejectGradeProposalAsync(own!.Id);
        Assert.Null(await h.BoulderService.GetActiveProposalAsync(s.BoulderId));
        Assert.Null((await s.BlockAsync(h.Owner)).Mine);

        // Somebody else's: a plain climber cannot make it go away, and their own vote for another grade stays.
        var (anna, ben) = (await s.ClimberAsync("anna"), await s.ClimberAsync("ben"));
        await s.VoteAsync(anna, "6A+");
        await s.VoteAsync(ben, "7A");
        var annas = await ProposalAsync(h, ben, s.BoulderId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.BoulderService.RejectGradeProposalAsync(annas!.Id));
        Assert.Equal("7A", (await s.BlockAsync(ben)).Mine?.Grade);
    }

    [Fact]
    public async Task WithNoSetterLeft_AnAdminMovesOnlyToAGradeSomebodyElseGave()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        await using (var db = h.CreateContext())
        {
            await db.WallMembers.Where(m => m.UserId == s.Setter.Id).ExecuteDeleteAsync();
        }

        await s.LogAsync(h.Owner);
        await s.VoteAsync(h.Owner, "7A");
        await s.VoteAsync(await s.ClimberAsync("anna"), "6B");

        await Assert.ThrowsAsync<InvalidOperationException>(() => s.As(h.Owner).DecideAsync(s.BoulderId, new GradeDecision("7A")));
        await s.As(h.Owner).DecideAsync(s.BoulderId, new GradeDecision("6B"));
        Assert.Equal("6B", (await s.BoulderAsync()).Grade);
    }

    [Fact]
    public async Task OnlyTheVoterSeesWhenTheyVoted_OthersSeeTheDay()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");
        await s.VoteAsync(climber, "6B");
        var at = new DateTimeOffset(2026, 12, 20, 19, 42, 7, TimeSpan.Zero);
        await using (var db = h.CreateContext())
        {
            await db.GradeVotes.ExecuteUpdateAsync(v => v.SetProperty(x => x.CreatedAt, at));
        }

        Assert.Equal(at, (await ProposalAsync(h, climber, s.BoulderId))!.CreatedAt);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero), (await ProposalAsync(h, s.Setter, s.BoulderId))!.CreatedAt);
    }

    [Fact]
    public async Task ASecondVoterForTheSameGrade_SeesTheirOwnTime_NotTheFirstVoters()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        await s.VoteAsync(await s.ClimberAsync("first"), "6B");
        var at = new DateTimeOffset(2026, 12, 20, 19, 42, 7, TimeSpan.Zero);
        await using (var db = h.CreateContext())
        {
            await db.GradeVotes.ExecuteUpdateAsync(v => v.SetProperty(x => x.CreatedAt, at));
        }

        var second = await s.ClimberAsync("second");
        var vote = await s.VoteAsync(second, "6B");
        Assert.Equal(vote.CreatedAt, (await ProposalAsync(h, second, s.BoulderId))!.CreatedAt);
    }

    private static Task<GradeProposal?> ProposalAsync(WallTestHarness h, User user, Guid boulderId)
    {
        h.ActingUser = user;
        return h.BoulderService.GetActiveProposalAsync(boulderId);
    }
}
