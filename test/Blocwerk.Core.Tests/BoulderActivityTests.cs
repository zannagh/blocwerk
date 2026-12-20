// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

public sealed class BoulderActivityTests
{
    [Fact]
    public void OnlyTheWriterOfALinkedAttemptGetsDelete()
    {
        var user = Guid.NewGuid();
        var entry = new ActivityLogEntry { Type = ActivityType.AttemptLogged, UserId = user, AttemptId = Guid.NewGuid() };

        Assert.Equal(entry.AttemptId, DeleteButtons.OwnAttempt(entry, user, false, null));
        Assert.Null(DeleteButtons.OwnAttempt(entry, Guid.NewGuid(), false, null));
        Assert.Null(DeleteButtons.OwnAttempt(entry, user, true, null)); // guest or read-only wall
        Assert.Null(DeleteButtons.OwnAttempt(entry, user, false, "share"));
        Assert.Null(DeleteButtons.OwnAttempt(entry, Guid.Empty, true, "share"));
        Assert.Null(DeleteButtons.OwnAttempt(entry, Guid.Empty, true, null)); // resting kiosk or visitor

        entry.Type = ActivityType.CommentAdded;
        Assert.Null(DeleteButtons.OwnAttempt(entry, user, false, null));
        entry.Type = ActivityType.AttemptLogged;
        entry.AttemptId = null;
        Assert.Null(DeleteButtons.OwnAttempt(entry, user, false, null));
    }

    [Fact]
    public async Task BackdatedFlashHasItsClimbDateAndDeletingItRestoresThePreviousSummary()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var boulder = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        var activity = new ActivityLogService(h.DbContextFactory, h.CurrentUser);
        var when = DateTimeOffset.UtcNow.Date.AddDays(-7);
        var before = await h.AttemptService.GetBoulderSummaryForUserAsync(boulder);
        var flash = await h.AttemptService.LogAttemptAsync(boulder, AttemptType.Flash, timestamp: new DateTimeOffset(when, TimeSpan.Zero), startsSession: false);

        var row = Assert.Single((await activity.GetBoulderActivityAsync(boulder)).Items);
        Assert.Equal(when, row.Attempt!.Timestamp.UtcDateTime);
        Assert.NotEqual(when, row.Timestamp.UtcDateTime.Date);
        Assert.True((await h.AttemptService.GetBoulderSummaryForUserAsync(boulder)).HasFlashed);
        await h.AttemptService.DeleteAttemptAsync(flash.Id);
        Assert.Empty((await activity.GetBoulderActivityAsync(boulder)).Items);
        Assert.Equal(before, await h.AttemptService.GetBoulderSummaryForUserAsync(boulder));
    }

    [Fact]
    public async Task OnlyAFullMemberGetsTheClimbDate()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var boulder = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        await h.AttemptService.LogAttemptAsync(boulder, AttemptType.Send, timestamp: DateTimeOffset.UtcNow.Date.AddDays(-3), startsSession: false);
        var activity = new ActivityLogService(h.DbContextFactory, h.CurrentUser);
        Assert.NotNull(Assert.Single((await activity.GetBoulderActivityAsync(boulder)).Items).Attempt);

        await using (var db = h.CreateContext())
        {
            var wall = await db.Walls.FirstAsync(w => w.Id == h.WallId);
            wall.ShareToken = "share-me";
            await db.SaveChangesAsync();
        }

        h.ActingUser = await h.AddMemberAsync("guest@test", WallRole.Guest);
        Assert.Null(Assert.Single((await activity.GetBoulderActivityAsync(boulder)).Items).Attempt);

        h.CurrentUser.GetCurrentUserAsync().Returns<Task<User>>(_ => throw new UnauthorizedAccessException());
        Assert.Null(Assert.Single((await activity.GetBoulderActivityAsync(boulder, shareToken: "share-me")).Items).Attempt);
    }

    [Fact]
    public async Task TheRestingKioskGetsNoClimbDateAndAPickedMemberDoes()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var boulder = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        await h.AttemptService.LogAttemptAsync(boulder, AttemptType.Send, timestamp: DateTimeOffset.UtcNow.Date.AddDays(-3), startsSession: false);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(h.WallId);
        var activity = new ActivityLogService(new KioskStampingFactory(h.DbContextFactory, kiosk), h.CurrentUser, kiosk);

        // Acting as a member, the tablet reads as that member.
        Assert.NotNull(Assert.Single((await activity.GetBoulderActivityAsync(boulder)).Items).Attempt);

        h.CurrentUser.GetCurrentUserAsync().Returns<Task<User>>(_ => throw new UnauthorizedAccessException());
        Assert.Null(Assert.Single((await activity.GetBoulderActivityAsync(boulder)).Items).Attempt);
    }

    [Fact]
    public async Task AVisitorOfAPublicWallGetsNoActivityRowsSoNoClimbDate()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var boulder = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        await h.AttemptService.LogAttemptAsync(boulder, AttemptType.Send, timestamp: DateTimeOffset.UtcNow.Date.AddDays(-3), startsSession: false);
        User visitor;
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsPublic, true));
            visitor = new User { Identifier = "visitor@test", DisplayName = "visitor", TermsAcceptedAt = DateTimeOffset.UtcNow };
            db.Users.Add(visitor);
            await db.SaveChangesAsync();
        }

        h.ActingUser = visitor;
        var activity = new ActivityLogService(new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On), h.CurrentUser);

        // A public-only reader reads no activity log at all, so there is no row that could carry the date.
        Assert.Empty((await activity.GetBoulderActivityAsync(boulder)).Items);
    }

    [Fact]
    public async Task AModeratorOfTheWallsGymGetsTheClimbDateWithoutAMemberRow()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var boulder = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        await h.AttemptService.LogAttemptAsync(boulder, AttemptType.Send, timestamp: DateTimeOffset.UtcNow.Date.AddDays(-3), startsSession: false);
        var moderator = await GymKit.AccountAsync(h, "gym-moderator");
        var (gym, _) = await GymKit.GymAsync(h, members: (moderator, GymRole.Moderator));
        await GymKit.PutWallIntoAsync(h, gym);

        h.ActingUser = moderator;
        var activity = new ActivityLogService(h.DbContextFactory, h.CurrentUser);
        Assert.NotNull(Assert.Single((await activity.GetBoulderActivityAsync(boulder)).Items).Attempt);
    }
}
