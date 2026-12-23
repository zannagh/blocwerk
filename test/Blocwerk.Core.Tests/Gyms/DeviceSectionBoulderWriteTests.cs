// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionBoulderKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Writing on a boulder in a gym's section from the app: the gym routes, and the routes a wall's boulder uses.</summary>
public sealed class DeviceSectionBoulderWriteTests
{
    [Fact]
    public async Task TheRoutesOfAWallsBoulder_TakeASectionsLogsStarsAndComments()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var kit = new ClimberKit(h, await GymKit.AccountAsync(h, "sam"));
        var attempts = new MeAttemptsController(kit.Attempts);
        var marks = new MeBoulderMarksController(kit.Feedback, kit.Projects, kit.Comments);

        var log = Ok<AttemptResponse>(await attempts.Log(new LogAttemptApiRequest { BoulderId = w.BoulderId, Type = AttemptType.Send }));
        Ok<OfflineActionResponse>(await marks.SetRating(new SetRatingRequest { BoulderId = w.BoulderId, Stars = 4 }));
        Ok<OfflineActionResponse>(await marks.AddComment(new AddCommentRequest { BoulderId = w.BoulderId, Text = "Nice" }));
        Ok<OfflineActionResponse>(await marks.RemoveRating(w.BoulderId));
        Assert.IsType<NoContentResult>(await attempts.Delete(log.Id));

        Assert.Equal((1, 0, 0, 0), await ClimberKit.CountAsync(h, w.BoulderId));
    }

    [Fact]
    public async Task AClip_IsAdded_ListedToItsUploader_AndDeletedByThemOrTheGymsPeople()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var uploader = new DeviceSectionBoulderKit(h, await GymSectionNamesTests.PersonAsync(h, "uploader", shares: true));
        var stranger = new DeviceSectionBoulderKit(h, await GymKit.AccountAsync(h, "stranger"));
        var clip = await uploader.Climber.AddVideoAsync(w.BoulderId);
        await ClimberKit.ConvertedAsync(h);

        var own = Assert.Single(Ok<List<DeviceBetaVideoResponse>>(await uploader.Videos.List(w.GymId, w.BoulderId)));
        var seen = Assert.Single(Ok<List<DeviceBetaVideoResponse>>(await stranger.Videos.List(w.GymId, w.BoulderId)));

        Assert.Equal((true, "uploader"), (own.Mine, own.UploaderName));
        Assert.Equal((false, Guid.Empty), (seen.Mine, seen.UploadedByUserId));
        Assert.Equal(404, Status(await stranger.Videos.Delete(w.GymId, w.BoulderId, clip.Id, null)));
        Ok<OfflineActionResponse>(await new DeviceSectionBoulderKit(h, w.Moderator).Videos.Delete(w.GymId, w.BoulderId, clip.Id, null));
        Assert.Empty(Ok<List<DeviceBetaVideoResponse>>(await uploader.Videos.List(w.GymId, w.BoulderId)));
    }

    [Fact]
    public async Task AClipOfSomebodyWhoDoesNotShare_IsListedToNobodyElse()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var uploader = new DeviceSectionBoulderKit(h, await GymKit.AccountAsync(h, "quiet"));
        await uploader.Climber.AddVideoAsync(w.BoulderId);
        await ClimberKit.ConvertedAsync(h);

        Assert.Single(Ok<List<DeviceBetaVideoResponse>>(await uploader.Videos.List(w.GymId, w.BoulderId)));
        Assert.Empty(Ok<List<DeviceBetaVideoResponse>>(await new DeviceSectionBoulderKit(h, w.Owner).Videos.List(w.GymId, w.BoulderId)));
    }

    [Fact]
    public async Task TheDaysLimitOfClips_IsAnsweredAsSuch()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = new DeviceSectionBoulderKit(h, await GymKit.AccountAsync(h, "busy"));
        for (var i = 0; i < SectionLimits.Videos; i++)
        {
            await climber.Climber.AddVideoAsync(w.BoulderId);
        }

        var refused = Assert.IsType<ObjectResult>(await climber.UploadAsync(w));

        Assert.Equal((409, SectionLimits.Message), (refused.StatusCode, Assert.IsType<OfflineActionError>(refused.Value).Message));
    }

    [Fact]
    public async Task AClipSentAgain_IsAnsweredAsSaved_AlsoWhenItReachedTheLimitOrTheClimberIsBarredSince()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var user = await GymKit.AccountAsync(h, "busy");
        var climber = new DeviceSectionBoulderKit(h, user);
        for (var i = 1; i < SectionLimits.Videos; i++)
        {
            await climber.Climber.AddVideoAsync(w.BoulderId);
        }

        // The day's last clip was saved, its answer never arrived.
        var (key, receipts) = (Guid.NewGuid(), new DeviceWriteReceiptService(h.DbContextFactory));
        await receipts.ClaimAsync(user.Id, key, DeviceBetaVideosController.ReceiptKind, w.BoulderId, CancellationToken.None);
        var last = await climber.Climber.AddVideoAsync(w.BoulderId);
        await receipts.CompleteAsync(user.Id, key, last.Id, CancellationToken.None);

        Assert.Equal(409, Status(await climber.UploadAsync(w)));
        Assert.True(Ok<OfflineActionResponse>(await climber.UploadAsync(w, key)).Applied);

        await using (var db = h.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = user.Id });
            await db.SaveChangesAsync();
        }

        Assert.True(Ok<OfflineActionResponse>(await climber.UploadAsync(w, key)).Applied);
    }

    [Fact]
    public async Task ABarredClimber_ReadsWhy_AndSomebodyWithoutTheRulesIsAskedForThem()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (barred, fresh) = (await GymKit.AccountAsync(h, "barred"), await GymKit.AccountAsync(h, "fresh"));
        await using (var db = h.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = barred.Id });
            await db.SaveChangesAsync();
            await db.Users.Where(u => u.Id == fresh.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.TermsAcceptedAt, (DateTimeOffset?)null));
        }

        fresh.TermsAcceptedAt = null;
        var refused = Assert.IsType<ObjectResult>(await new DeviceSectionBoulderKit(h, barred).UploadAsync(w));
        var asked = Assert.IsType<ObjectResult>(await new DeviceSectionBoulderKit(h, fresh).UploadAsync(w));

        Assert.Equal((403, GymClimberAccess.NotNow), (refused.StatusCode, Assert.IsType<OfflineActionError>(refused.Value).Message));
        Assert.Equal((403, TermsNotAcceptedException.Code), (asked.StatusCode, Assert.IsType<OfflineActionError>(asked.Value).Code));
    }

    [Fact]
    public async Task AGradeVote_NeedsALog_IsCounted_TakenBack_AndDecidedByTheGymsPeople()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var sam = new DeviceSectionBoulderKit(h, await GymKit.AccountAsync(h, "sam"));
        var vote = new DeviceGradeVoteRequest("6B", null);
        Assert.Equal(403, Status(await sam.Votes.Put(w.GymId, w.BoulderId, vote)));
        await sam.Climber.Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);

        var cast = Assert.Single(Ok<DeviceGradeVotes>(await sam.Votes.Put(w.GymId, w.BoulderId, vote)).Laps);
        Assert.Equal(("6B", false), (cast.Mine?.Grade, cast.CanDecide));
        Assert.Null(Assert.Single(Ok<DeviceGradeVotes>(await sam.Votes.Delete(w.GymId, w.BoulderId)).Laps).Mine);
        Ok<DeviceGradeVotes>(await sam.Votes.Put(w.GymId, w.BoulderId, vote));

        var team = new DeviceSectionBoulderKit(h, w.Moderator);
        var block = Assert.Single(Ok<DeviceGradeVotes>(await team.Votes.Get(w.GymId, w.BoulderId)).Laps);
        var seen = block.Votes.Select(v => new DeviceGradeVoteSeen(v.Grade, v.Count)).ToList();
        var move = new DeviceGradeDecisionRequest("move", "6B", block.SetGrade, seen);
        Assert.Equal("6B", Assert.Single(Ok<DeviceGradeVotes>(await team.Votes.Decide(w.GymId, w.BoulderId, move)).Laps).SetGrade);
        Assert.Equal(409, Status(await team.Votes.Decide(w.GymId, w.BoulderId, move)));
        Assert.Equal(400, Status(await team.Votes.Put(w.GymId, w.BoulderId, new DeviceGradeVoteRequest(" ", null))));
    }
}
