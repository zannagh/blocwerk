// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>Only a member of the boulder's wall may propose a grade for it; anybody else is refused and nothing is stored.</summary>
public sealed class GradeProposalMemberGuardTests
{
    [Fact]
    public async Task ANonMember_CannotProposeAGrade()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "B", "6A", [new BoulderHoldInput(holds[0].Id)]);
        var stranger = new User { Identifier = "stranger@test", DisplayName = "Stranger" };
        await using (var db = h.CreateContext())
        {
            db.Users.Add(stranger);
            await db.SaveChangesAsync();
        }

        h.ActingUser = stranger;
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => h.BoulderService.ProposeGradeAsync(boulder.Id, "7A"));

        Assert.Equal(BoulderMemberGuard.NotAMember, refused.Message);
        await using var check = h.CreateContext();
        Assert.False(await check.GradeVotes.AnyAsync());
    }

    [Fact]
    public async Task AMember_StillProposesAGrade()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "B", "6A", [new BoulderHoldInput(holds[0].Id)]);
        h.ActingUser = await h.AddMemberAsync("climber@test", WallRole.Member);

        await h.AttemptService.LogAttemptAsync(boulder.Id, Enums.AttemptType.Send);
        var proposal = await h.BoulderService.ProposeGradeAsync(boulder.Id, "7A");

        Assert.Equal("7A", proposal.ProposedGrade);
    }
}
