// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// A dispute in a gym's section that ends by something other than a decision closes its discussion, also while a person acts
/// and the section is not opened for them: the lapse is housekeeping, no write of that person.
/// </summary>
public sealed class GymSectionLapseTests
{
    [Fact]
    public async Task TakingBackTheLog_ClosesTheTalk_WithThePersonActing()
    {
        using var h = new WallTestHarness();
        var (w, climber) = await TalkAsync(h);
        Guid attempt;
        await using (var db = h.CreateContext())
        {
            attempt = (await db.Attempts.SingleAsync(a => a.UserId == climber.Id)).Id;
        }

        await new ClimberKit(h, climber).Attempts.DeleteAttemptAsync(attempt);

        await AssertClosedAsync(h, w);
    }

    [Fact]
    public async Task TakingTheVoteBack_ClosesTheTalk_WithThePersonActing()
    {
        using var h = new WallTestHarness();
        var (w, climber) = await TalkAsync(h);

        await GymSectionGradeTests.As(h, climber).WithdrawAsync(w.BoulderId, 1);

        await AssertClosedAsync(h, w);
    }

    [Fact]
    public async Task ASuspension_ClosesTheTalk_WithTheAdminActing()
    {
        using var h = new WallTestHarness();
        var (w, climber) = await TalkAsync(h);
        var admin = new User { Identifier = "app-admin@test", DisplayName = "App Admin", Role = IdentityRole.Admin };
        await using (var seed = h.CreateContext())
        {
            seed.Users.Add(admin);
            await seed.SaveChangesAsync();
        }

        h.ActingUser = admin;
        using var fixture = await RecognitionFixture.CreateAsync(h);
        await new UserSuspensionService(h.DbContextFactory, h.CurrentUser, NullLogger<UserSuspensionService>.Instance, fixture.Runners.Queue, fixture.Queue)
            .SuspendAsync(climber.Id);

        await AssertClosedAsync(h, w);
    }

    [Fact]
    public async Task ErasingTheAccount_ClosesTheTalk()
    {
        using var h = new WallTestHarness();
        var (w, climber) = await TalkAsync(h);
        h.ActingUser = climber;

        await new AccountDeletionService(h.DbContextFactory, Substitute.For<IBetaVideoStorage>(), h.CurrentUser, NullLogger<AccountDeletionService>.Instance)
            .DeleteAsync(climber.Id);

        await AssertClosedAsync(h, w);
    }

    [Fact]
    public async Task TakingDownABarredPersonsWork_ClosesTheTalk()
    {
        using var h = new WallTestHarness();
        var (w, climber) = await TalkAsync(h);
        Guid bar;
        await using (var db = h.CreateContext())
        {
            var row = new GymBar { GymId = w.GymId, UserId = climber.Id, BarredById = w.Owner.Id };
            db.GymBars.Add(row);
            await db.SaveChangesAsync();
            bar = row.Id;
        }

        await GymBarTests.BarsAs(h, w.Owner).TakeDownAsync(w.GymId, bar);

        await AssertClosedAsync(h, w);
    }

    [Fact]
    public async Task AMerge_WithBothVoting_KeepsTheTalkOpenForTheOneVoteLeft_AndRefusesNothing()
    {
        using var h = new WallTestHarness();
        var (w, climber) = await TalkAsync(h);
        var other = await GymKit.AccountAsync(h, "other");
        await new ClimberKit(h, other).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await GymSectionGradeTests.As(h, other).CastAsync(w.BoulderId, 1, "6B", seen: null);

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(climber.Id, other.Id);

        await using var db = h.CreateContext();
        Assert.Equal(1, await db.GradeVotes.IgnoreQueryFilters().CountAsync(v => v.BoulderId == w.BoulderId));
        Assert.Equal(1, await db.GradeDiscussions.IgnoreQueryFilters().CountAsync(d => d.ResolvedAt == null));
    }

    // A boulder set by the owner at 6A, a climber who logged it, voted 6B and wrote in the discussion.
    private static async Task<(SectionWorld World, User Climber)> TalkAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await using (var db = h.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == w.BoulderId)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Grade, "6A").SetProperty(b => b.CreatedByUserId, w.Owner.Id));
        }

        await new ClimberKit(h, climber).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await GymSectionGradeTests.As(h, climber).CastAsync(w.BoulderId, 1, "6B", seen: null);
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(climber);
        await new GradeDisputeThreadService(h.DbContextFactory, current, NullLogger<GradeDisputeThreadService>.Instance)
            .PostAsync(w.BoulderId, 1, "Harder.");
        return (w, climber);
    }

    private static async Task AssertClosedAsync(WallTestHarness h, SectionWorld w)
    {
        await using var db = h.CreateContext();
        Assert.Equal(0, await db.GradeDiscussions.IgnoreQueryFilters().CountAsync(d => d.BoulderId == w.BoulderId && d.ResolvedAt == null));
        Assert.Equal(1, await db.GradeDiscussions.IgnoreQueryFilters().CountAsync(d => d.BoulderId == w.BoulderId && d.ResolvedAt != null));
    }
}
