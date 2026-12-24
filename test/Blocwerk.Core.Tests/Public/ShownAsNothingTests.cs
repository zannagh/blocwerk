// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Who answered "nothing" is on no way out of a public wall, not even under a made-up name, and may come back to one.</summary>
public sealed class ShownAsNothingTests
{
    private static readonly DateTimeOffset Yesterday = DateTimeOffset.UtcNow.AddDays(-1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Nothing_IsNothing_OnEveryWayOut_AlsoForTheOwner(bool owner)
    {
        using var w = await WorldAsync();
        var who = owner ? w.Harness.Owner : w.Hidden;
        await w.CommentAsync(who, "my words");
        await GuestKit.ClimbAsync(w, who, Yesterday, Yesterday);
        var video = await w.VideoAsync(who);
        await w.CommentAsync(w.Sharing, "other words");
        await SetByAsync(w, who);
        Assert.True(await PublicWallKit.Service(w.Harness).ShowLeaderboardAsync(w.Harness.WallId, true));
        var before = await PageAsync(w);
        Assert.Single(before.Leaderboard!, r => r.Hidden);
        Assert.NotEqual("a setter", before.Credits[w.BoulderId]);
        Assert.Equal(2, await PlaceholdersAsync(w));

        await AnswerAsync(w, who, ShownAs.Nothing);

        var page = await PageAsync(w);
        var guest = await GuestKit.BoulderAsync(w);
        await using var db = w.Harness.RootContextFactory.CreateDbContext();
        Assert.Empty(page.Leaderboard!);
        Assert.NotEqual(before.Stamp, page.Stamp);
        Assert.Empty(page.People.Activity);
        Assert.Equal("a setter", page.Credits[w.BoulderId]);
        Assert.Equal("other words", Assert.Single(guest.Comments).Text);
        Assert.Empty(guest.Activity);

        // No placeholder either: its number and order would tell that somebody wrote there.
        Assert.Equal(1, await PlaceholdersAsync(w));
        Assert.Null(await PublicPeople.OneAsync(db, w.Harness.WallId, who.Id, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => w.VideosForNobody().GetThumbnailAsync(video));
    }

    /// <summary>As for whoever left the wall: their comments leave no placeholder behind.</summary>
    [Fact]
    public async Task WhoLeftTheWall_LeavesNoPlaceholder()
    {
        using var w = await WorldAsync();
        await w.CommentAsync(w.Hidden, "my words");
        Assert.Equal(1, await PlaceholdersAsync(w));

        await using (var db = w.Harness.CreateContext())
        {
            await db.WallMembers.Where(m => m.UserId == w.Hidden.Id).ExecuteDeleteAsync();
        }

        Assert.Equal(0, await PlaceholdersAsync(w));
    }

    [Fact]
    public async Task TheMembersOfTheWall_SeeWhoAnsweredNothing_AsBefore()
    {
        using var w = await WorldAsync();
        await w.CommentAsync(w.Hidden, "my words");
        await AnswerAsync(w, w.Hidden, ShownAs.Nothing);
        var h = w.Harness;
        h.ActingUser = w.Sharing;

        var comments = new CommentService(h.DbContextFactory, h.CurrentUser, h.ActivityLog, NullLogger<CommentService>.Instance);

        Assert.Equal(w.Hidden.Id, Assert.Single((await comments.GetCommentsAsync(w.BoulderId)).Items).UserId);
    }

    /// <summary>Should both ever be stored, the objection counts and not the name.</summary>
    [Fact]
    public async Task Hidden_WinsOverSharing()
    {
        using var w = await WorldAsync();
        await using (var db = w.Harness.CreateContext())
        {
            await db.Users.Where(u => u.Id == w.Sharing.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.HiddenOnPublicWalls, true));
        }

        await using var read = w.Harness.RootContextFactory.CreateDbContext();
        Assert.False(await PublicSharingConsent.SharesAsync(read, w.Sharing.Id));
        Assert.Null(await PublicPeople.OneAsync(read, w.Harness.WallId, w.Sharing.Id, default));
        Assert.Equal(ShownAs.Nothing, OwnSharingAnswer.OnPublicWalls(await read.Users.SingleAsync(u => u.Id == w.Sharing.Id)));
    }

    [Fact]
    public async Task BackToAMadeUpName_ShowsNoCommentWrittenBefore()
    {
        using var w = await WorldAsync();
        await w.CommentAsync(w.Hidden, "before");
        await AnswerAsync(w, w.Hidden, ShownAs.Nothing);
        var asked = DateTimeOffset.UtcNow;

        await AnswerAsync(w, w.Hidden, ShownAs.MadeUp);

        Assert.InRange((await NoticeKit.MomentsAsync(w)).First!.Value, asked, DateTimeOffset.UtcNow);
        await using (var db = w.Harness.CreateContext())
        {
            await db.BoulderComments.ExecuteUpdateAsync(s => s.SetProperty(c => c.CreatedAt, asked.AddMinutes(-1)));
            db.Add(NoticeKit.Comment(w, w.Hidden, "after", DateTimeOffset.UtcNow.AddMinutes(1)));
            await db.SaveChangesAsync();
        }

        Assert.Equal("after", Assert.Single((await GuestKit.BoulderAsync(w)).Comments).Text);
    }

    [Fact]
    public async Task TheMoment_MovesOnlyOnTheWayBack_AndNeverFromNever()
    {
        using var w = await WorldAsync();
        var told = (await NoticeKit.MomentsAsync(w)).First;
        await AnswerAsync(w, w.Hidden, ShownAs.MadeUp);
        await AnswerAsync(w, w.Hidden, ShownAs.Nothing);
        Assert.Equal(told, (await NoticeKit.MomentsAsync(w)).First);

        await NoticeKit.ToldAsync(w, w.Hidden, null);
        await AnswerAsync(w, w.Hidden, ShownAs.MadeUp);
        Assert.Null((await NoticeKit.MomentsAsync(w)).First);
    }

    [Fact]
    public async Task AfterTheName_ThereIsNoMadeUpOne_AndTheRefusalChangesNothing()
    {
        using var w = await WorldAsync();
        await AnswerAsync(w, w.Hidden, ShownAs.Name);
        await Assert.ThrowsAsync<MadeUpNameRefusedException>(() => AnswerAsync(w, w.Hidden, ShownAs.MadeUp));
        Assert.Equal((true, true, false), await StoredAsync(w.Harness, w.Hidden.Id));

        await AnswerAsync(w, w.Hidden, ShownAs.Nothing);
        await Assert.ThrowsAsync<MadeUpNameRefusedException>(() => AnswerAsync(w, w.Hidden, ShownAs.MadeUp));
        Assert.Equal((false, true, true), await StoredAsync(w.Harness, w.Hidden.Id));
    }

    /// <summary>An app that knows only the switch.</summary>
    [Fact]
    public async Task TheOldSwitch_EndsNothingWhenItGoesOn_AndLeavesItWhenItIsOff()
    {
        using var w = await WorldAsync();
        var service = MeProfileControllerTests.RealCurrentUser(w.Harness, w.Hidden);
        await service.SetShownOnPublicWallsAsync(ShownAs.Nothing);

        await service.SetSharesInfoOnPublicWallsAsync(false);
        Assert.Equal((false, false, true), await StoredAsync(w.Harness, w.Hidden.Id));

        await service.SetSharesInfoOnPublicWallsAsync(true);
        Assert.Equal((true, true, false), await StoredAsync(w.Harness, w.Hidden.Id));
    }

    [Theory]
    [InlineData(ShownAs.Nothing, ShownAs.MadeUp, false)]
    [InlineData(ShownAs.MadeUp, ShownAs.Nothing, false)]
    [InlineData(ShownAs.Nothing, ShownAs.Name, true)]
    [InlineData(ShownAs.Name, ShownAs.Nothing, true)]
    public async Task TwoAccountsBecomeOne_AndNothingOnEitherCounts(ShownAs source, ShownAs target, bool sharedBefore)
    {
        using var w = await WorldAsync();
        var h = w.Harness;
        await AnswerAsync(w, w.Hidden, source);
        var to = await h.AddMemberAsync("to@test", WallRole.Member);
        await AnswerAsync(w, to, target);

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(w.Hidden.Id, to.Id);

        Assert.Equal((false, sharedBefore, true), await StoredAsync(h, to.Id));
    }

    /// <summary>Who shared and stopped has the answer "nothing" without a stored one; their comments must not get the other account's name.</summary>
    [Fact]
    public async Task TwoAccountsBecomeOne_AndWhoStoppedSharingWithTheOldSwitch_CountsAsNothing()
    {
        using var w = await WorldAsync();
        var h = w.Harness;
        await w.CommentAsync(w.Hidden, "my words");
        var from = MeProfileControllerTests.RealCurrentUser(h, w.Hidden);
        await from.SetSharesInfoOnPublicWallsAsync(true);
        await from.SetSharesInfoOnPublicWallsAsync(false);
        Assert.Equal((false, true, false), await StoredAsync(h, w.Hidden.Id));
        var to = await h.AddMemberAsync("to@test", WallRole.Member);
        await AnswerAsync(w, to, ShownAs.Name);

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(w.Hidden.Id, to.Id);

        Assert.Equal((false, true, true), await StoredAsync(h, to.Id));
        Assert.Empty((await GuestKit.BoulderAsync(w)).Comments);
    }

    [Fact]
    public async Task AnErasure_ClearsTheAnswer()
    {
        using var h = new WallTestHarness();
        var fixture = await DeletionFixture.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == fixture.LeaverId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.HiddenOnPublicWalls, true).SetProperty(u => u.HiddenInGyms, true));
        }

        Assert.True(await fixture.Service.DeleteAsync(fixture.LeaverId));

        await using var after = h.CreateContext();
        Assert.False(await after.Users.IgnoreQueryFilters().AnyAsync(u => u.HiddenOnPublicWalls || u.HiddenInGyms));
    }

    // Everybody was told long ago, so comments of who does not share are shown.
    private static async Task<VisitorContentWorld> WorldAsync()
    {
        var w = await VisitorContentWorld.CreateAsync();
        await GuestKit.ShowCommentsFromAsync(w, DateTimeOffset.UtcNow.AddYears(-1));
        return w;
    }

    private static Task AnswerAsync(VisitorContentWorld w, User who, ShownAs answer) =>
        MeProfileControllerTests.RealCurrentUser(w.Harness, who).SetShownOnPublicWallsAsync(answer);

    private static async Task<PublicGuestPage> PageAsync(VisitorContentWorld w) => (await GuestKit.Reader(w).ReadAsync(w.Harness.WallId))!;

    private static async Task SetByAsync(VisitorContentWorld w, User who)
    {
        await using var db = w.Harness.CreateContext();
        await db.Boulders.Where(b => b.Id == w.BoulderId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Grade, "6B").SetProperty(b => b.CreatedByUserId, who.Id));
    }

    private static async Task<int> PlaceholdersAsync(VisitorContentWorld w) =>
        JsonDocument.Parse((await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId))!).RootElement.GetArrayLength();

    private static async Task<(bool Shares, bool Before, bool Hidden)> StoredAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        var u = await db.Users.SingleAsync(x => x.Id == userId);
        return (u.SharesInfoOnPublicWalls, u.SharedInfoBefore, u.HiddenOnPublicWalls);
    }
}
