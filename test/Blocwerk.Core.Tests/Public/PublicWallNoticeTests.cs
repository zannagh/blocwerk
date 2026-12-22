// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Members of a public wall are told once that visitors can read what they write from now on.</summary>
public sealed class PublicWallNoticeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMemberOfAPublicWall_IsToldOnce_AndUnderWhichName(bool shares)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var service = Service(w, shares ? w.Sharing : w.Hidden);

        var notice = await service.CurrentAsync();
        Assert.Equal(shares, notice!.Shares);
        Assert.Single(notice.Walls);
        await service.CloseAsync(notice.AsOf);

        Assert.Null(await service.CurrentAsync());
        Assert.NotNull(await Service(w, shares ? w.Hidden : w.Sharing).CurrentAsync());
    }

    [Fact]
    public async Task NobodyElseIsTold_NotAStranger_NotOnAKiosk_NotOfAPrivateWall_NotWhileSwitchedOff()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var stranger = await MeProfileControllerTests.AddUserAsync(w.Harness, "stranger@test");
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);

        Assert.Null(await Service(w, stranger).CurrentAsync());
        Assert.Null(await new PublicWallNoticeService(w.Harness.DbContextFactory, VisitorContentWorld.Nobody(), PublicWallsSwitch.On, Substitute.For<IKioskContext>()).CurrentAsync());
        Assert.Null(await Service(w, w.Hidden, kiosk: kiosk).CurrentAsync());
        Assert.Null(await Service(w, w.Hidden, PublicWallsSwitch.Off).CurrentAsync());
        await w.SetPublicAsync(false);
        Assert.Null(await Service(w, w.Hidden).CurrentAsync());
    }

    /// <summary>Made public while the notice was open: closing it must not swallow the new one.</summary>
    [Fact]
    public async Task AWallMadePublicLater_IsToldAgain_AlsoWhenItHappenedBeforeTheFirstNoticeWasClosed()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var service = Service(w, w.Hidden);
        var notice = (await service.CurrentAsync())!;
        await MadePublicAsync(w, DateTimeOffset.UtcNow.AddMilliseconds(5));

        await service.CloseAsync(notice.AsOf);
        var again = await service.CurrentAsync();
        await Task.Delay(20);
        await service.CloseAsync((await service.CurrentAsync())!.AsOf);

        Assert.NotNull(again);
        Assert.Null(await service.CurrentAsync());
    }

    [Fact]
    public async Task WhoJoinsAPublicWallAfterClosingTheNotice_IsToldAgain()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var service = Service(w, w.Hidden);
        await service.CloseAsync((await service.CurrentAsync())!.AsOf);
        Assert.Null(await service.CurrentAsync());

        await using (var db = w.Harness.CreateContext())
        {
            await db.WallMembers.Where(m => m.UserId == w.Hidden.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.JoinedAt, DateTimeOffset.UtcNow.AddMinutes(1)));
        }

        Assert.NotNull(await service.CurrentAsync());
    }

    [Fact]
    public async Task WhatWasWrittenWhileTheWallWasPrivate_StaysWithTheMembers()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        await GuestKit.ShowCommentsFromAsync(w, now.AddDays(-9), told: false);
        await using (var db = w.Harness.CreateContext())
        {
            db.AddRange(Comment(w, w.Hidden, "while private", now.AddDays(-5)), Comment(w, w.Sharing, "shared", now.AddDays(-4)), Comment(w, w.Hidden, "since then", now.AddDays(-1)));
            await db.SaveChangesAsync();
        }

        await ToldAsync(w, w.Hidden, now.AddDays(-9));
        Assert.Equal(3, (await GuestKit.BoulderAsync(w)).Comments.Count);
        await MadePublicAsync(w, now.AddDays(-3));

        Assert.Equal(["shared", "since then"], (await GuestKit.BoulderAsync(w)).Comments.Select(c => c.Text));
    }

    /// <summary>The comment and the row that says there is one. Boulders and climbs do not wait for the notice.</summary>
    [Fact]
    public async Task WhoWasNeverTold_HasNoCommentReadByVisitors_AndNoRowAboutOne()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        await GuestKit.ShowCommentsFromAsync(w, now.AddDays(-9), told: false);
        await CommentedAsync(w, w.Hidden, "untold", now.AddDays(-2));
        await GuestKit.ClimbAsync(w, w.Hidden, now.AddDays(-2), now.AddDays(-2));

        var untold = await GuestKit.BoulderAsync(w);
        await ToldAsync(w, w.Hidden, now.AddDays(-3));
        var told = await GuestKit.BoulderAsync(w);

        Assert.Empty(untold.Comments);
        Assert.Equal([ActivityType.AttemptLogged], untold.Activity.Select(a => a.Type));
        Assert.Equal("untold", Assert.Single(told.Comments).Text);
        Assert.Equal(2, told.Activity.Count);
    }

    /// <summary>The press counts, by the server's clock: what was written while the page stood open was written untold.</summary>
    [Fact]
    public async Task OnlyWhatIsWrittenAfterThePress_IsRead_AndNoLaterPressOrOldTabMovesIt()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await GuestKit.ShowCommentsFromAsync(w, DateTimeOffset.UtcNow.AddDays(-9), told: false);
        var service = Service(w, w.Hidden);
        var opened = (await service.CurrentAsync())!;
        await Task.Delay(20);
        await CommentedAsync(w, w.Hidden, "before the press", DateTimeOffset.UtcNow);
        await Task.Delay(20);

        await service.CloseAsync(opened.AsOf);
        var first = await MomentsAsync(w);
        await Task.Delay(20);
        await CommentedAsync(w, w.Hidden, "after the press", DateTimeOffset.UtcNow);
        await MadePublicAsync(w, DateTimeOffset.UtcNow);
        await Task.Delay(20);
        var second = (await service.CurrentAsync())!;
        await service.CloseAsync(second.AsOf);
        var later = await MomentsAsync(w);
        await MadePublicAsync(w, DateTimeOffset.UtcNow.AddSeconds(-2));
        await service.CloseAsync(opened.AsOf);

        Assert.Null(opened.CommentsSince);
        Assert.NotNull(second.CommentsSince);
        Assert.True(first.First > opened.AsOf);
        Assert.Equal(first.First, later.First);
        Assert.True(later.Seen > first.Seen);
        Assert.Equal(later, await MomentsAsync(w));
    }

    /// <summary>Closing the notice for a second wall must not hide what the first one shows.</summary>
    [Fact]
    public async Task ASecondWall_HasItsOwnLimit_AndTheFirstKeepsWhatItShows()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        await GuestKit.ShowCommentsFromAsync(w, now.AddDays(-9), told: false);
        await ToldAsync(w, w.Hidden, now.AddDays(-5));
        await CommentedAsync(w, w.Hidden, "on the first", now.AddDays(-4));
        await using (var db = w.Harness.CreateContext())
        {
            var second = new Wall { Name = "Second", OwnerId = w.Harness.Owner.Id, IsPublic = true };
            db.AddRange(
                second,
                new WallMember { WallId = second.Id, UserId = w.Hidden.Id, JoinedAt = now.AddDays(-6) },
                new ActivityLogEntry { WallId = second.Id, UserId = w.Harness.Owner.Id, Type = ActivityType.WallMadePublic, Timestamp = now.AddDays(-1) });
            await db.WallMembers.Where(m => m.UserId == w.Hidden.Id).ExecuteUpdateAsync(s => s.SetProperty(m => m.JoinedAt, now.AddDays(-20)));
            await db.SaveChangesAsync();
        }

        var service = Service(w, w.Hidden);
        var notice = (await service.CurrentAsync())!;
        await service.CloseAsync(notice.AsOf);

        Assert.Equal(["Second"], notice.Walls);
        Assert.Equal(now.AddDays(-1), notice.CommentsSince!.Value, TimeSpan.FromSeconds(1));
        Assert.Equal("on the first", Assert.Single((await GuestKit.BoulderAsync(w)).Comments).Text);
    }

    [Fact]
    public async Task ASharerWhoWasNeverTold_IsReadWhileTheyShare_AndNotAfterwards()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await GuestKit.ShowCommentsFromAsync(w, DateTimeOffset.UtcNow.AddDays(-9), told: false);
        await CommentedAsync(w, w.Sharing, "shared", DateTimeOffset.UtcNow.AddDays(-2));

        Assert.Single((await GuestKit.BoulderAsync(w)).Comments);
        Assert.True((await Service(w, w.Sharing).CurrentAsync()) is { Shares: true, LeftOut: false });
        await w.SetSharingAsync(w.Sharing.Id, false);
        Assert.Empty((await GuestKit.BoulderAsync(w)).Comments);
        Assert.True((await Service(w, w.Sharing).CurrentAsync()) is { Shares: false, LeftOut: true });
    }

    /// <summary>The comments of an account that was never told must not become readable by joining one that was.</summary>
    [Theory]
    [InlineData(-5, -2, -2)]
    [InlineData(-2, -5, -2)]
    [InlineData(null, -5, null)]
    [InlineData(-5, null, null)]
    public async Task TwoAccountsBecomeOne_AndTheLaterMomentCounts_OrNone(int? source, int? target, int? expected)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        var other = await MeProfileControllerTests.AddUserAsync(w.Harness, "other@test");
        await ToldAsync(w, other, source is { } s ? now.AddDays(s) : null);
        await ToldAsync(w, w.Hidden, target is { } t ? now.AddDays(t) : null);

        await new Services.AccountMergeService(w.Harness.DbContextFactory, Microsoft.Extensions.Logging.Abstractions.NullLogger<Services.AccountMergeService>.Instance)
            .MergeUsersAsync(other.Id, w.Hidden.Id);

        var (first, seen) = await MomentsAsync(w);
        Assert.Equal(expected is { } e ? now.AddDays(e) : null, first);
        Assert.Equal(expected is null ? null : now.AddDays(Math.Min(source!.Value, target!.Value)), seen);
    }

    [Fact]
    public async Task AWallBeingUpdated_IsToldAboutToo_AndNobodyIsStoredAsToldWithoutANotice()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using (var db = w.Harness.CreateContext())
        {
            await db.Walls.ExecuteUpdateAsync(s => s.SetProperty(x => x.UnderMaintenance, true));
        }

        Assert.NotNull(await Service(w, w.Hidden).CurrentAsync());
        await w.SetPublicAsync(false);
        await Service(w, w.Hidden).CloseAsync(DateTimeOffset.UtcNow);
        Assert.Equal((null, null), await MomentsAsync(w));
    }

    [Fact]
    public void TheCard_SaysTheTruthToEachReader()
    {
        var first = new PublicWallNotice(["Attic", "Garage"], false, false, null, DateTimeOffset.UtcNow);

        Assert.Equal("Attic & Garage are open to visitors", Web.Components.Shared.PublicWallNoticeCard.Title(first));
        Assert.Contains("the comments you write there from now on", Web.Components.Shared.PublicWallNoticeCard.Text(first), StringComparison.Ordinal);
        Assert.Contains(
            "the comments you wrote there since 3 January 2027",
            Web.Components.Shared.PublicWallNoticeCard.Text(first with { CommentsSince = new DateTimeOffset(2027, 1, 3, 9, 0, 0, TimeSpan.Zero) }),
            StringComparison.Ordinal);
        Assert.Contains(
            "visitors see none of your comments",
            Web.Components.Shared.PublicWallNoticeCard.Text(first with { LeftOut = true }),
            StringComparison.Ordinal);
        var sharer = Web.Components.Shared.PublicWallNoticeCard.Text(first with { Shares = true });
        Assert.Contains("your name, your comments, your videos", sharer, StringComparison.Ordinal);
        Assert.DoesNotContain("from now on", sharer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheApp_ReadsTheNoticeAndMarksItAsSeen()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var controller = new MePublicWallNoticeController(Service(w, w.Hidden));

        var notice = Assert.IsType<PublicWallNoticeResponse>(Assert.IsType<OkObjectResult>(await controller.Get(default)).Value);
        Assert.IsType<BadRequestObjectResult>(await controller.Seen(new PublicWallNoticeSeenRequest(null), default));
        Assert.Equal((null, null), await MomentsAsync(w));
        Assert.IsType<NoContentResult>(await controller.Seen(new PublicWallNoticeSeenRequest(notice.AsOf), default));

        Assert.IsType<NoContentResult>(await controller.Get(default));
        Assert.NotNull((await MomentsAsync(w)).First);
    }

    private static async Task<(DateTimeOffset? First, DateTimeOffset? Seen)> MomentsAsync(VisitorContentWorld w)
    {
        await using var db = w.Harness.CreateContext();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == w.Hidden.Id);
        return (user.PublicWallNoticeFirstSeenAt, user.PublicWallNoticeSeenAt);
    }

    private static Task ToldAsync(VisitorContentWorld w, User user, DateTimeOffset? at) => GuestKit.ToldAsync(w, user, at);

    // A comment with its entry in the activity.
    private static async Task CommentedAsync(VisitorContentWorld w, User by, string text, DateTimeOffset at)
    {
        await using var db = w.Harness.CreateContext();
        db.AddRange(
            Comment(w, by, text, at),
            new ActivityLogEntry { WallId = w.Harness.WallId, BoulderId = w.BoulderId, UserId = by.Id, Type = ActivityType.CommentAdded, Timestamp = at });
        await db.SaveChangesAsync();
    }

    private static BoulderComment Comment(VisitorContentWorld w, User by, string text, DateTimeOffset at) =>
        new() { BoulderId = w.BoulderId, UserId = by.Id, Text = text, CreatedAt = at };

    private static async Task MadePublicAsync(VisitorContentWorld w, DateTimeOffset at)
    {
        await using var db = w.Harness.CreateContext();
        db.Add(new ActivityLogEntry { WallId = w.Harness.WallId, UserId = w.Harness.Owner.Id, Type = ActivityType.WallMadePublic, Timestamp = at });
        await db.SaveChangesAsync();
    }

    // The unfiltered factory: the membership filter of the app's contexts is not what decides here.
    private static PublicWallNoticeService Service(VisitorContentWorld w, User user, PublicWallsSwitch? publicWalls = null, IKioskContext? kiosk = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(user);
        return new PublicWallNoticeService(w.Harness.DbContextFactory, current, publicWalls ?? PublicWallsSwitch.On, kiosk ?? Substitute.For<IKioskContext>());
    }
}
