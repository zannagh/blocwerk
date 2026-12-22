// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What climbers write in a gym's section: who may, how much, and who may take it away again.</summary>
public sealed class GymClimberContentTests
{
    [Fact]
    public async Task AClimber_Comments_Logs_Rates_AndUploads_AndOthersSeeIt()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = new ClimberKit(h, await GymKit.AccountAsync(h, "climber"));

        foreach (var write in climber.Writes(w.BoulderId).Values)
        {
            await write();
        }

        Assert.Equal((1, 1, 1, 1), await ClimberKit.CountAsync(h, w.BoulderId));
        var other = new ClimberKit(h, await GymKit.AccountAsync(h, "other"));
        Assert.Single((await other.Comments.GetCommentsAsync(w.BoulderId)).Items);
        Assert.Empty(await other.Attempts.GetAttemptsForBoulderAsync(w.BoulderId));
        Assert.Empty(await new ClimberKit(h, w.Moderator).Attempts.GetAttemptsForBoulderAsync(w.BoulderId));
        Assert.Single(await climber.Attempts.GetAttemptsForBoulderAsync(w.BoulderId));
        await ClipStates.PutAsync(h, Assert.Single(await climber.Videos.GetVideosAsync(w.BoulderId)).Id, ClipStates.Converted);
        var video = Assert.Single(await other.Videos.GetVideosAsync(w.BoulderId));
        Assert.NotNull(await other.Videos.GetThumbnailAsync(video.Id));
        await using var db = h.CreateContext();
        Assert.Null((await db.Activities.SingleAsync()).WallId);
        Assert.Equal(3, await db.ActivityLog.CountAsync(e => e.WallId == w.SectionId && e.Type >= ActivityType.AttemptLogged));
    }

    [Theory]
    [InlineData("barred")]
    [InlineData("hidden")]
    [InlineData("archived")]
    [InlineData("suspended")]
    public async Task WhoMayNotTakePart_WritesNothing_ButTakesTheirOwnAway(string state)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var user = await GymKit.AccountAsync(h, "climber");
        var climber = new ClimberKit(h, user);
        foreach (var write in climber.Writes(w.BoulderId).Values)
        {
            await write();
        }

        await SetAsync(h, w, user, state);

        foreach (var (name, write) in climber.Writes(w.BoulderId))
        {
            Assert.True(await Record.ExceptionAsync(write) is InvalidOperationException, $"{name} was not refused while {state}");
        }

        Assert.Equal((1, 1, 1, 1), await ClimberKit.CountAsync(h, w.BoulderId));
        await RemoveAllAsync(h, climber, w.BoulderId);
        Assert.Equal((0, 0, 0, 0), await ClimberKit.CountAsync(h, w.BoulderId));
    }

    [Fact]
    public async Task OtherPeoplesContent_IsTakenAwayByWhoRunsTheGym_AndNobodyElse()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = new ClimberKit(h, await GymKit.AccountAsync(h, "climber"));
        var comment = await climber.Comments.AddCommentAsync(w.BoulderId, "Nice");
        var log = await climber.Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        var video = await climber.AddVideoAsync(w.BoulderId);
        var stranger = new ClimberKit(h, await GymKit.AccountAsync(h, "stranger"));
        var otherGym = new ClimberKit(h, (await GymKit.GymAsync(h, "Another gym")).Owner);
        foreach (var kit in new[] { stranger, otherGym })
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => kit.Comments.DeleteCommentAsync(comment.Id));
            await Assert.ThrowsAsync<InvalidOperationException>(() => kit.Attempts.DeleteAttemptAsync(log.Id));
            await Assert.ThrowsAsync<InvalidOperationException>(() => kit.Videos.DeleteVideoAsync(video.Id));
        }

        var moderator = new ClimberKit(h, w.Moderator);
        await SectionKit.SectionsAs(h, w.Moderator).SetArchivedAsync(w.SectionId, archived: true);
        await moderator.Comments.DeleteCommentAsync(comment.Id);
        await moderator.Videos.DeleteVideoAsync(video.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => moderator.Attempts.DeleteAttemptAsync(log.Id));
        Assert.Equal((0, 1, 0, 0), await ClimberKit.CountAsync(h, w.BoulderId));
    }

    [Fact]
    public async Task ADaysLimit_HoldsAcrossSections_AndAfterDeleting_ButNotForWhoRunsTheGym()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var user = await GymKit.AccountAsync(h, "climber");
        var climber = new ClimberKit(h, user);
        var next = await SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "Slab");
        await SeedEntriesAsync(h, next.Id, user.Id, SectionLimits.Comments - 1, SectionLimits.Videos - 1);
        await SeedEntriesAsync(h, next.Id, w.Moderator.Id, SectionLimits.Comments, SectionLimits.Videos);

        // What they wrote on a wall they are a member of does not count.
        await h.SeedWallAsync(holdCount: 0);
        await using (var db = h.CreateContext())
        {
            db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = user.Id, Role = WallRole.Member });
            await db.SaveChangesAsync();
        }

        await SeedEntriesAsync(h, h.WallId, user.Id, SectionLimits.Comments, SectionLimits.Videos);

        var last = await climber.Comments.AddCommentAsync(w.BoulderId, "Nice");
        var video = await climber.AddVideoAsync(w.BoulderId);
        await climber.Comments.DeleteCommentAsync(last.Id);
        await climber.Videos.DeleteVideoAsync(video.Id);

        Assert.Equal(SectionLimits.Message, (await Assert.ThrowsAsync<UserFacingException>(() => climber.Comments.AddCommentAsync(w.BoulderId, "Again"))).Message);
        await Assert.ThrowsAsync<UserFacingException>(() => climber.AddVideoAsync(w.BoulderId));
        await Assert.ThrowsAsync<UserFacingException>(() => climber.Videos.EnsureCanUploadAsync(w.BoulderId));
        await climber.Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await new ClimberKit(h, w.Moderator).Comments.AddCommentAsync(w.BoulderId, "Reset on Monday");
        await using (var db = h.CreateContext())
        {
            await db.ActivityLog.ExecuteUpdateAsync(s => s.SetProperty(e => e.Timestamp, DateTimeOffset.UtcNow.AddHours(-25)));
        }

        await climber.Comments.AddCommentAsync(w.BoulderId, "Next day");
    }

    private static async Task SeedEntriesAsync(WallTestHarness h, Guid sectionId, Guid userId, int comments, int videos)
    {
        await using var db = h.CreateContext();
        db.ActivityLog.AddRange(Enumerable.Range(0, comments + videos).Select(i => new ActivityLogEntry
        {
            WallId = sectionId,
            UserId = userId,
            Type = i < comments ? ActivityType.CommentAdded : ActivityType.BetaVideoUploaded,
        }));
        await db.SaveChangesAsync();
    }

    private static async Task SetAsync(WallTestHarness h, SectionWorld w, User user, string state)
    {
        await using var db = h.CreateContext();
        switch (state)
        {
            case "barred":
                db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = user.Id, BarredById = w.Owner.Id });
                await db.SaveChangesAsync();
                break;
            case "hidden":
                await GymKit.HideAsync(h, w.GymId);
                break;
            case "archived":
                await SectionKit.SectionsAs(h, w.Moderator).SetArchivedAsync(w.SectionId, archived: true);
                break;
            default:
                await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
                break;
        }
    }

    private static async Task RemoveAllAsync(WallTestHarness h, ClimberKit climber, Guid boulderId)
    {
        await using var db = h.CreateContext();
        await climber.Comments.DeleteCommentAsync((await db.BoulderComments.SingleAsync(c => c.BoulderId == boulderId)).Id);
        await climber.Attempts.DeleteAttemptAsync((await db.Attempts.SingleAsync(a => a.BoulderId == boulderId)).Id);
        await climber.Videos.DeleteVideoAsync((await db.BetaVideos.SingleAsync(v => v.BoulderId == boulderId)).Id);
        await climber.Feedback.RemoveRatingAsync(boulderId);
        Assert.False(await climber.Feedback.SetFavoriteAsync(boulderId, false));
        Assert.False(await climber.Feedback.IsFavoritedAsync(boulderId));
        Assert.False(await climber.Projects.SetProjectAsync(boulderId, false));
        Assert.False(await climber.Projects.IsProjectAsync(boulderId));
    }
}
