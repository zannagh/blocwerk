// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Whom a gym's reports and bars leave out: the reader's own, other gyms, walls, and accounts that are none.</summary>
public sealed class GymModerationEdgeTests
{
    [Fact]
    public async Task AReportAboutSomebodyWhoLaterHelpsRunTheGym_IsNotShownToThem()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (author, reporter) = (await GymKit.AccountAsync(h, "author"), await GymKit.AccountAsync(h, "reporter"));
        var report = await ReportCommentAsync(h, w, author, reporter);
        await GymKit.JoinAsync(h, w.Owner, w.GymId, author, GymRole.Moderator);

        Assert.Empty(await GymSectionReportTests.ReportsAs(h, author).ListAsync(w.GymId, openOnly: false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => GymSectionReportTests.ReportsAs(h, author).DismissAsync(w.GymId, report.Id));
        Assert.Single(await GymSectionReportTests.ReportsAs(h, w.Moderator).ListAsync(w.GymId, openOnly: true));
    }

    [Fact]
    public async Task ACommentItsAuthorDeleted_IsStillReported_WithoutItsText()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (author, reporter) = (await GymKit.AccountAsync(h, "author"), await GymKit.AccountAsync(h, "reporter"));
        var report = await ReportCommentAsync(h, w, author, reporter);
        Assert.NotNull(Assert.Single(await GymSectionReportTests.ReportsAs(h, w.Owner).ListAsync(w.GymId, openOnly: true)).Text);

        await new ClimberKit(h, author).Comments.DeleteCommentAsync(report.TargetId);

        Assert.Null(Assert.Single(await GymSectionReportTests.ReportsAs(h, w.Owner).ListAsync(w.GymId, openOnly: true)).Text);
    }

    [Fact]
    public async Task ASuspendedModerator_IsNotToldOfAReport()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == w.Moderator.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
        }

        var push = Substitute.For<IPushNotificationService>();
        await ReportCommentAsync(h, w, await GymKit.AccountAsync(h, "author"), await GymKit.AccountAsync(h, "reporter"), push);

        await push.Received(1).NotifyContentReportedAsync(
            w.SectionId, Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { w.Owner.Id })), Arg.Any<IReadOnlyCollection<Guid>>());
    }

    [Theory]
    [InlineData(WallKind.Section, false)]
    [InlineData(WallKind.Board, true)]
    public async Task WhatSomebodyLeftInAnotherGym_OrOnAWallOfThisOne_BarsNobody(WallKind kind, bool thisGym)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var other = (await GymKit.GymAsync(h, "Another gym")).GymId;
        Guid comment;
        await using (var db = h.CreateContext())
        {
            var place = new Wall { Name = "Elsewhere", OwnerId = w.Owner.Id, Kind = kind, GymId = thisGym ? w.GymId : other, UnderMaintenance = kind == WallKind.Section };
            var boulder = new Boulder { WallId = place.Id, Name = "Green one", CreatedByUserId = w.Owner.Id };
            var written = new BoulderComment { BoulderId = boulder.Id, UserId = climber.Id, Text = "Nice" };
            db.AddRange(place, boulder, written);
            await db.SaveChangesAsync();
            comment = written.Id;
        }

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => GymBarTests.BarsAs(h, w.Owner).BarAsync(w.GymId, ReportTargetKind.Comment, comment));

        Assert.Equal(GymBarService.NotFoundMessage, refused.Message);
    }

    [Fact]
    public async Task TheAccountOfDeletedPeople_CannotBeBarred()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            if (!await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == GhostUser.Id))
            {
                db.Users.Add(GhostUser.Create());
            }

            db.BoulderComments.Add(new BoulderComment { BoulderId = w.BoulderId, UserId = GhostUser.Id, Text = "Nice" });
            await db.SaveChangesAsync();
        }

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => GymBarTests.BarAsync(h, w, GhostUser.Create()));

        Assert.Equal(GymBarService.NotPossibleMessage, refused.Message);
    }

    [Fact]
    public async Task TheList_HasTheBarsOfThisGymOnly()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var (otherId, otherOwner) = await GymKit.GymAsync(h, "Another gym");
        await using (var db = h.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = otherId, UserId = climber.Id, BarredById = otherOwner.Id });
            await db.SaveChangesAsync();
        }

        Assert.Empty(await GymBarTests.BarsAs(h, w.Owner).ListAsync(w.GymId));
        Assert.Single(await GymBarTests.BarsAs(h, otherOwner).ListAsync(otherId));
    }

    private static async Task<ContentReport> ReportCommentAsync(
        WallTestHarness h, SectionWorld w, User author, User reporter, IPushNotificationService? push = null)
    {
        var comment = await new ClimberKit(h, author).Comments.AddCommentAsync(w.BoulderId, "Rude words");
        return await GymSectionReportTests.FileAsync(h, reporter, ReportTargetKind.Comment, comment.Id, push);
    }
}
