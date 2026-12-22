// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Taking back what one wrote in a gym's section: only one's own, and never on a wall's kiosk tablet.</summary>
public sealed class GymSectionTakeBackTests
{
    [Fact]
    public async Task OnAKioskTablet_ASectionIsClosed_AlsoForWhatOneWroteThere()
    {
        using var h = new WallTestHarness();
        var (w, climber) = await WithACommentAsync(h);
        await h.SeedWallAsync(holdCount: 0);
        await using var db = ContextOf(h, climber);
        Assert.True(await GymClimberAccess.MayTakeBackAsync(db, w.BoulderId));
        Assert.True(await ModerationRights.MayRemoveAsync(db, w.SectionId, climber.Id, climber.Id, CancellationToken.None));

        db.KioskWallId = h.WallId;

        Assert.False(await GymClimberAccess.OpenAsync(db, w.SectionId, climber.Id, SectionAccess.Read));
        Assert.False(await GymClimberAccess.MayTakeBackAsync(db, w.BoulderId));
        Assert.False(await ModerationRights.MayRemoveAsync(db, w.SectionId, climber.Id, climber.Id, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => RemoveCommentAsync(db));
    }

    [Fact]
    public async Task ASaveThatRemovesSomebodyElsesComment_IsRefused_OnesOwnIsNot()
    {
        using var h = new WallTestHarness();
        var (_, climber) = await WithACommentAsync(h);
        await using (var other = ContextOf(h, await GymKit.AccountAsync(h, "other")))
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => RemoveCommentAsync(other));
        }

        await using var own = ContextOf(h, climber);
        await RemoveCommentAsync(own);
        Assert.False(await own.BoulderComments.IgnoreQueryFilters().AnyAsync());
    }

    // As in the app, where the feed adds its own row for the section to the same save (SectionKit.WorldAsync attaches it).
    [Theory]
    [InlineData("log")]
    [InlineData("comment")]
    [InlineData("video")]
    [InlineData("rating")]
    [InlineData("vote")]
    public async Task WithTheFeedAttached_OnesOwnGoes_AndSomebodyElsesIsStillRefused(string what)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var user = await GymKit.AccountAsync(h, "climber");
        var climber = new ClimberKit(h, user);
        if (what == "vote")
        {
            // Only who logged the boulder votes.
            await climber.Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
            await GymSectionGradeTests.As(h, user).CastAsync(w.BoulderId, 1, "6B", seen: null);
        }
        else
        {
            await climber.Writes(w.BoulderId)[what]();
        }

        var fed = await LastOfTheFeedAsync(h, w.SectionId);

        // Past every service, by a save alone: the guard is what refuses, and it leaves no row of the feed either.
        foreach (var who in new[] { await GymKit.AccountAsync(h, "other"), w.Moderator })
        {
            await using var others = ContextOf(h, who);
            others.Remove(await RowAsync(others, what));
            var refused = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => others.SaveChangesAsync());
            Assert.Equal(SectionWriteInterceptor.Refusal, refused.Message);
        }

        Assert.Equal(fed, await LastOfTheFeedAsync(h, w.SectionId));

        await (what == "vote" ? GymSectionGradeTests.As(h, user).WithdrawAsync(w.BoulderId, 1) : TakeBackAsync(h, climber, w.BoulderId, what));

        await using var db = h.CreateContext();
        Assert.Null(await RowAsync(db, what));
        Assert.True(await LastOfTheFeedAsync(h, w.SectionId) > fed, "the feed was not attached, so this proves nothing");
    }

    // A row of the feed beside somebody's own opens nothing for what else is in the save.
    [Fact]
    public async Task WithTheFeedAttached_OnesOwnGoing_TakesNothingElseAlong()
    {
        using var h = new WallTestHarness();
        var (w, climber) = await WithACommentAsync(h);
        await new ClimberKit(h, await GymKit.AccountAsync(h, "other")).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);

        await using (var db = ContextOf(h, climber))
        {
            db.Remove(await RowAsync(db, "comment"));
            db.Remove(await RowAsync(db, "log"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => db.SaveChangesAsync());
        }

        await using (var db = ContextOf(h, climber))
        {
            db.Remove(await RowAsync(db, "comment"));
            db.BoulderComments.Add(new BoulderComment { BoulderId = w.BoulderId, UserId = climber.Id, Text = "Another one" });
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => db.SaveChangesAsync());
        }

        Assert.Equal((1, 1, 0, 0), await ClimberKit.CountAsync(h, w.BoulderId));
    }

    private static async Task<long> LastOfTheFeedAsync(WallTestHarness h, Guid sectionId)
    {
        await using var db = h.CreateContext();
        return await db.WallChanges.IgnoreQueryFilters().Where(c => c.WallId == sectionId).MaxAsync(c => (long?)c.Seq) ?? 0;
    }

    private static async Task<object> RowAsync(BlocwerkDbContext db, string what) => (what switch
    {
        "log" => await db.Attempts.IgnoreQueryFilters().SingleOrDefaultAsync(),
        "comment" => await db.BoulderComments.IgnoreQueryFilters().SingleOrDefaultAsync(),
        "video" => await db.BetaVideos.IgnoreQueryFilters().SingleOrDefaultAsync(),
        "vote" => await db.GradeVotes.IgnoreQueryFilters().SingleOrDefaultAsync(),
        _ => (object?)await db.BoulderRatings.IgnoreQueryFilters().SingleOrDefaultAsync(),
    })!;

    private static async Task TakeBackAsync(WallTestHarness h, ClimberKit climber, Guid boulderId, string what)
    {
        await using var db = h.CreateContext();
        await (what switch
        {
            "log" => climber.Attempts.DeleteAttemptAsync((await db.Attempts.IgnoreQueryFilters().SingleAsync()).Id),
            "comment" => climber.Comments.DeleteCommentAsync((await db.BoulderComments.IgnoreQueryFilters().SingleAsync()).Id),
            "video" => climber.Videos.DeleteVideoAsync((await db.BetaVideos.IgnoreQueryFilters().SingleAsync()).Id),
            _ => climber.Feedback.RemoveRatingAsync(boulderId),
        });
    }

    private static async Task<(SectionWorld World, User Climber)> WithACommentAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await new ClimberKit(h, climber).Comments.AddCommentAsync(w.BoulderId, "Nice one");
        return (w, climber);
    }

    private static BlocwerkDbContext ContextOf(WallTestHarness h, User who)
    {
        var db = h.CreateContext();
        db.CurrentUserId = who.Id;
        return db;
    }

    private static async Task RemoveCommentAsync(BlocwerkDbContext db)
    {
        db.BoulderComments.Remove(await db.BoulderComments.IgnoreQueryFilters().SingleAsync());
        await db.SaveChangesAsync();
    }
}
