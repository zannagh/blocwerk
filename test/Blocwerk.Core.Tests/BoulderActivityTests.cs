// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;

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
}
