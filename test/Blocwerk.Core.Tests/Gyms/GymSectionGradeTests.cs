// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Grades in a gym's section: any climber who logged a boulder says what it felt like, the gym's people decide.</summary>
public sealed class GymSectionGradeTests
{
    [Fact]
    public async Task AClimberVotes_AndWhoRunsTheGymDecides_NotWhoeverAddedTheBoulder()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (setter, climber) = (await GymKit.AccountAsync(h, "setter"), await GymKit.AccountAsync(h, "climber"));
        await PrepareAsync(h, w, setter.Id);
        await new ClimberKit(h, climber).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);

        await As(h, climber).CastAsync(w.BoulderId, 1, "6B", seen: null);

        var block = Assert.Single(await As(h, climber).GetAsync(w.BoulderId));
        Assert.Equal((true, false), (block.CanVote, block.CanDecide));
        foreach (var who in new[] { setter, climber, (await GymKit.GymAsync(h, "Another gym")).Owner })
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => As(h, who).DecideAsync(w.BoulderId, new GradeDecision("6B")));
            Assert.Equal(BoulderService.GradeDecisionMessage, refused.Message);
        }

        Assert.True(Assert.Single(await As(h, w.Moderator).GetAsync(w.BoulderId)).CanDecide);
        await As(h, w.Moderator).DecideAsync(w.BoulderId, new GradeDecision("6B"));
        await using var db = h.CreateContext();
        Assert.Equal("6B", (await db.Boulders.SingleAsync(b => b.Id == w.BoulderId)).Grade);
    }

    [Fact]
    public async Task SomebodyBarred_ReadsTheVotes_AndTakesTheirOwnBack_ButCastsNone()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await PrepareAsync(h, w, w.Owner.Id);
        await new ClimberKit(h, climber).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await As(h, climber).CastAsync(w.BoulderId, 1, "6B", seen: null);
        await using (var db = h.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = climber.Id, BarredById = w.Owner.Id });
            await db.SaveChangesAsync();
        }

        Assert.False(Assert.Single(await As(h, climber).GetAsync(w.BoulderId)).CanVote);
        await Assert.ThrowsAsync<InvalidOperationException>(() => As(h, climber).CastAsync(w.BoulderId, 1, "6C", seen: null));
        await As(h, climber).WithdrawAsync(w.BoulderId, 1);
        await using var after = h.CreateContext();
        Assert.Empty(await after.GradeVotes.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task ASuspendedModerator_NoLongerDecides()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using var db = h.CreateContext();
        Assert.Equal(new[] { w.Owner.Id, w.Moderator.Id }.Order(), (await GradeDeciders.SettersAsync(db, w.BoulderId)).Order());

        await db.Users.Where(u => u.Id == w.Moderator.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));

        Assert.Equal([w.Owner.Id], await GradeDeciders.SettersAsync(db, w.BoulderId));
    }

    private static async Task PrepareAsync(WallTestHarness h, SectionWorld w, Guid addedBy)
    {
        await using var db = h.CreateContext();
        await db.Boulders.Where(b => b.Id == w.BoulderId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Grade, "6A").SetProperty(b => b.CreatedByUserId, addedBy));
    }

    private static GradeVoteService As(WallTestHarness h, User who)
    {
        var current = NSubstitute.Substitute.For<ICurrentUserService>();
        NSubstitute.SubstituteExtensions.Returns(current.GetCurrentUserAsync(), who);
        return new GradeVoteService(h.DbContextFactory, current, NullLogger.Instance);
    }
}
