// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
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
        await service.CloseAsync(notice);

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

        await service.CloseAsync(notice);
        var again = await service.CurrentAsync();
        await service.CloseAsync(again! with { AsOf = DateTimeOffset.UtcNow.AddMinutes(1) });

        Assert.NotNull(again);
        Assert.Null(await service.CurrentAsync());
    }

    [Fact]
    public async Task WhoJoinsAPublicWallAfterClosingTheNotice_IsToldAgain()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var service = Service(w, w.Hidden);
        await service.CloseAsync((await service.CurrentAsync())!);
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
        await GuestKit.ShowCommentsFromAsync(w, now.AddDays(-9));
        await using (var db = w.Harness.CreateContext())
        {
            db.AddRange(Comment(w, w.Hidden, "while private", now.AddDays(-5)), Comment(w, w.Sharing, "shared", now.AddDays(-4)), Comment(w, w.Hidden, "since then", now.AddDays(-1)));
            await db.SaveChangesAsync();
        }

        Assert.Equal(3, (await GuestKit.BoulderAsync(w)).Comments.Count);
        await MadePublicAsync(w, now.AddDays(-3));

        Assert.Equal(["shared", "since then"], (await GuestKit.BoulderAsync(w)).Comments.Select(c => c.Text));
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
