// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What must hold before a gym can add its first section: who can be barred, whose logs are read, drafts, rules and tablets.</summary>
public sealed class GymSectionRulesTests
{
    [Theory]
    [InlineData("comment")]
    [InlineData("log")]
    [InlineData("rating")]
    [InlineData("video")]
    [InlineData("vote")]
    public async Task WhoLeftOnlyOneKindOfThing_CanBeBarred(string kind)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        if (kind == "vote")
        {
            await using var db = h.CreateContext();
            db.GradeVotes.Add(new GradeVote { BoulderId = w.BoulderId, UserId = climber.Id, Lap = 1, Grade = "6A" });
            await db.SaveChangesAsync();
        }
        else
        {
            await new ClimberKit(h, climber).Writes(w.BoulderId)[kind]();
        }

        await GymBarTests.BarsAs(h, w.Owner).BarAsync(w.GymId, climber.Id);

        await using var after = h.CreateContext();
        Assert.True(await after.GymBars.AnyAsync(b => b.GymId == w.GymId && b.UserId == climber.Id));
    }

    [Fact]
    public async Task ASend_TellsNobodyWhoClimbedInASection_ButTheSetterOnAWall()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await h.SeedWallAsync(holdCount: 0);
        var push = Substitute.For<IPushNotificationService>();
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(h.Owner);
        var attempts = new AttemptService(h.DbContextFactory, current, NullLogger<AttemptService>.Instance, push);
        var onWall = await BoulderAsync(h, h.WallId, h.Owner.Id, draft: false);

        await attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await attempts.LogAttemptAsync(onWall, AttemptType.Send);

        await push.DidNotReceive().NotifyAscentAsync(w.BoulderId, Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<int?>());
        await push.Received(1).NotifyAscentAsync(onWall, h.Owner.Id, false, Arg.Any<int?>());
    }

    [Fact]
    public async Task WhoHasNotAcceptedTheRules_IsAskedForThem()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await WithoutRulesAsync(h);

        foreach (var (name, write) in new ClimberKit(h, climber).Writes(w.BoulderId))
        {
            Assert.True(await Record.ExceptionAsync(write) is TermsNotAcceptedException, $"{name} did not ask for the rules");
        }
    }

    [Fact]
    public async Task LoggingThroughTheApi_WithoutTheRules_AnswersWithTheirCode()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var controller = new MeAttemptsController(new ClimberKit(h, await WithoutRulesAsync(h)).Attempts);

        var answer = Assert.IsType<ObjectResult>(await controller.Log(new LogAttemptApiRequest { BoulderId = w.BoulderId, Type = AttemptType.Send }));

        Assert.Equal((403, TermsNotAcceptedException.Code), (answer.StatusCode, Assert.IsType<OfflineActionError>(answer.Value).Code));
    }

    [Fact]
    public async Task DecidingOnAGrade_WithoutTheRules_AsksForThem()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await WithoutRulesAsync(h);

        await Assert.ThrowsAsync<TermsNotAcceptedException>(() => VotesAs(h.DbContextFactory, climber).DecideAsync(w.BoulderId, new GradeDecision("6B")));
    }

    [Theory]
    [InlineData("barred")]
    [InlineData("archived")]
    [InlineData("hidden")]
    [InlineData("suspended")]
    [InlineData("tablet")]
    public async Task WhoCouldNotTakePartAnyway_IsRefused_NotAskedForTheRules(string state)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await h.SeedWallAsync(holdCount: 0);
        var climber = await WithoutRulesAsync(h);
        await using (var db = h.CreateContext())
        {
            if (state == "barred")
            {
                db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = climber.Id, BarredById = w.Owner.Id });
                await db.SaveChangesAsync();
            }

            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.SectionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, state != "archived"));
            await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == w.GymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsHidden, state == "hidden"));
            await db.Users.Where(u => u.Id == climber.Id && state == "suspended").ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
        }

        foreach (var (name, write) in new ClimberKit(h, climber, state == "tablet" ? Tablet(h) : null).Writes(w.BoulderId))
        {
            Assert.True(await Record.ExceptionAsync(write) is InvalidOperationException, $"{name} was not refused as such");
        }
    }

    [Fact]
    public async Task ADraft_IsOpenToWhoAddedIt_AndTheGymsPeople_Only()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (author, other) = (await GymKit.AccountAsync(h, "author"), await GymKit.AccountAsync(h, "other"));
        var draft = await BoulderAsync(h, w.SectionId, author.Id, draft: true);
        foreach (var who in new[] { author, w.Moderator })
        {
            await new ClimberKit(h, who).Comments.AddCommentAsync(draft, "Nearly done");
        }

        var stranger = new ClimberKit(h, other);
        foreach (var (name, write) in stranger.Writes(draft))
        {
            Assert.True(await Record.ExceptionAsync(write) is InvalidOperationException, $"{name} was not refused");
        }

        Assert.Empty((await stranger.Comments.GetCommentsAsync(draft)).Items);
        Assert.Equal(2, (await new ClimberKit(h, author).Comments.GetCommentsAsync(draft)).Items.Count);
    }

    [Fact]
    public async Task OnATablet_TheVotesOfASectionAreNotRead_ByTheGymsPeopleEither()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await h.SeedWallAsync(holdCount: 0);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.Grade, "6A"));
        }

        Assert.Single(await VotesAs(h.DbContextFactory, w.Moderator).GetAsync(w.BoulderId));
        Assert.Empty(await VotesAs(Tablet(h), w.Moderator).GetAsync(w.BoulderId));
    }

    [Fact]
    public async Task OnATablet_NobodyTakesTheirClipBackInASection_ButElsewhere()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await h.SeedWallAsync(holdCount: 0);
        var climber = await GymKit.AccountAsync(h, "climber");
        var clip = await new ClimberKit(h, climber).AddVideoAsync(w.BoulderId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new ClimberKit(h, climber, Tablet(h)).Videos.DeleteVideoAsync(clip.Id));
        Assert.Equal((0, 0, 0, 1), await ClimberKit.CountAsync(h, w.BoulderId));

        await new ClimberKit(h, climber).Videos.DeleteVideoAsync(clip.Id);
        Assert.Equal((0, 0, 0, 0), await ClimberKit.CountAsync(h, w.BoulderId));
    }

    private static async Task<User> WithoutRulesAsync(WallTestHarness h)
    {
        var climber = await GymKit.AccountAsync(h, "climber");
        await using var db = h.CreateContext();
        await db.Users.Where(u => u.Id == climber.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.TermsAcceptedAt, (DateTimeOffset?)null));
        return climber;
    }

    private static IDbContextFactory<BlocwerkDbContext> Tablet(WallTestHarness h)
    {
        var tablet = Substitute.For<IDbContextFactory<BlocwerkDbContext>>();
        tablet.CreateDbContextAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            var db = h.CreateContext();
            db.KioskWallId = h.WallId;
            return db;
        });
        return tablet;
    }

    private static GradeVoteService VotesAs(IDbContextFactory<BlocwerkDbContext> contexts, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GradeVoteService(contexts, current, NullLogger.Instance);
    }

    private static async Task<Guid> BoulderAsync(WallTestHarness h, Guid wallId, Guid userId, bool draft)
    {
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = wallId, Name = "Mine", CreatedByUserId = userId, IsDraft = draft };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }
}
