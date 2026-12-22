// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>Setters without a member row on the wall: a gym's people and the wall's owner see the votes and decide.</summary>
public sealed class GradeVoteStandingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASetterWithoutAMemberRow_SeesTheVotes_AndDecides(bool throughTheGym)
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var setter = throughTheGym ? s.Setter : h.Owner;
        if (throughTheGym)
        {
            var (gym, _) = await GymKit.GymAsync(h, "Blockhaus", (setter, GymRole.Moderator));
            await GymKit.PutWallIntoAsync(h, gym);
        }

        await SetByAsync(h, s, setter);
        await s.VoteAsync(await s.ClimberAsync("climber"), "6B");

        var block = await s.BlockAsync(setter);
        Assert.Equal((true, true, false), (block.Disputed, block.CanDecide, block.CanVote));
        Assert.True(await h.BoulderService.CanDecideGradeAsync(s.BoulderId));
        var proposal = await h.BoulderService.GetActiveProposalAsync(s.BoulderId);
        Assert.Equal("6B", proposal!.ProposedGrade);

        await h.BoulderService.AcceptGradeProposalAsync(proposal.Id, "6B");
        Assert.Equal("6B", (await s.BoulderAsync()).Grade);
    }

    [Fact]
    public async Task SomebodyOffTheWall_StillReadsNothing()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        await s.VoteAsync(await s.ClimberAsync("climber"), "6B");
        var stranger = await GymKit.AccountAsync(h, "stranger");

        Assert.Empty(await s.As(stranger).GetAsync(s.BoulderId));
        Assert.Null(await h.BoulderService.GetActiveProposalAsync(s.BoulderId));
        Assert.False(await h.BoulderService.CanProposeGradeAsync(s.BoulderId));
    }

    // The boulder's only setter, with no member row on the wall.
    private static async Task SetByAsync(WallTestHarness h, GradeVoteScenario s, User setter)
    {
        await using var db = h.CreateContext();
        await db.Boulders.Where(b => b.Id == s.BoulderId).ExecuteUpdateAsync(b => b.SetProperty(x => x.CreatedByUserId, setter.Id));
        await db.BoulderSetters.Where(x => x.BoulderId == s.BoulderId).ExecuteDeleteAsync();
        await db.WallMembers.Where(m => m.WallId == h.WallId && m.UserId == setter.Id).ExecuteDeleteAsync();
    }
}
