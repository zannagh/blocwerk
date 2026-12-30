// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What is one's own can be deleted over the app's routes also after the section was closed.</summary>
public sealed class DeviceSectionTakeBackTests
{
    [Fact]
    public async Task InAClosedSection_WhatIsOnesOwn_Goes_AndNobodyElses()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var user = await GymKit.AccountAsync(h, "climber");
        var mine = new DeviceSectionBoulderKit(h, user);
        await mine.Climber.Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);
        await GymSectionGradeTests.As(h, user).CastAsync(w.BoulderId, 1, "6B", seen: null);
        await mine.Climber.Comments.AddCommentAsync(w.BoulderId, "Nice one");
        await mine.Climber.Feedback.SetRatingAsync(w.BoulderId, 4);
        var clip = await mine.Climber.AddVideoAsync(w.BoulderId);
        await SectionKit.SectionsAs(h, w.Moderator).SetArchivedAsync(w.SectionId, true);

        var other = new DeviceSectionBoulderKit(h, await GymKit.AccountAsync(h, "other"));
        Assert.Equal(404, DeviceSectionBoulderKit.Status(await other.Videos.Delete(w.GymId, w.BoulderId, clip.Id, null)));
        Assert.Equal(200, DeviceSectionBoulderKit.Status(await other.Votes.Delete(w.GymId, w.BoulderId)));
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.BetaVideos.IgnoreQueryFilters().CountAsync());
        Assert.Equal(1, await db.GradeVotes.IgnoreQueryFilters().CountAsync());

        Assert.Equal(200, DeviceSectionBoulderKit.Status(await mine.Videos.Delete(w.GymId, w.BoulderId, clip.Id, null)));
        Assert.Equal(200, DeviceSectionBoulderKit.Status(await mine.Votes.Delete(w.GymId, w.BoulderId)));
        await mine.Climber.Comments.DeleteCommentAsync((await db.BoulderComments.IgnoreQueryFilters().SingleAsync()).Id);
        await mine.Climber.Attempts.DeleteAttemptAsync((await db.Attempts.IgnoreQueryFilters().SingleAsync()).Id);

        await mine.Climber.Feedback.RemoveRatingAsync(w.BoulderId);

        Assert.Equal(0, await db.BoulderRatings.IgnoreQueryFilters().CountAsync());
        Assert.Equal(0, await db.BetaVideos.IgnoreQueryFilters().CountAsync());
        Assert.Equal(0, await db.GradeVotes.IgnoreQueryFilters().CountAsync());
        Assert.Equal(0, await db.BoulderComments.IgnoreQueryFilters().CountAsync());
        Assert.Equal(0, await db.Attempts.IgnoreQueryFilters().CountAsync());
    }
}
