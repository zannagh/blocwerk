// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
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
    public void ABackdatedLogKeepsItsPickedDayAndATapIsShownOnlyWhenItWasLate()
    {
        var picked = new DateTime(2026, 12, 1, 23, 45, 31, 700);
        var stored = ActivityClimbDate.Backdated(picked);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 23, 45, 0, TimeSpan.Zero), stored);

        var loggedLater = new ActivityLogEntry { Timestamp = new DateTimeOffset(2026, 12, 20, 0, 10, 5, 123, TimeSpan.Zero), Attempt = new Attempt { Timestamp = stored } };
        Assert.Equal((stored, true), ActivityClimbDate.Of(loggedLater));

        // Near midnight a tap is the same instant as its row: nothing to add, and no shifted day from comparing UTC dates.
        var tap = new DateTimeOffset(2026, 12, 19, 23, 59, 58, 412, TimeSpan.Zero);
        var tapRow = new ActivityLogEntry { Timestamp = tap.AddSeconds(2), Attempt = new Attempt { Timestamp = tap } };
        Assert.Null(ActivityClimbDate.Of(tapRow));

        // A tap queued offline and delivered a day later is a real instant: shown, to be localized.
        var queued = new ActivityLogEntry { Timestamp = tap.AddDays(1), Attempt = new Attempt { Timestamp = tap } };
        Assert.Equal((tap, false), ActivityClimbDate.Of(queued));
        Assert.Null(ActivityClimbDate.Of(new ActivityLogEntry()));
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
}
