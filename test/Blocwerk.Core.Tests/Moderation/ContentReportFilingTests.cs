// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>Filing a report: what may be reported by whom, who is told, and the limits.</summary>
public sealed class ContentReportFilingTests
{
    [Fact]
    public async Task AMembersReport_KeepsTheText_AndTellsTheWallAdminsAndTheAppAdmins()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var push = Substitute.For<IPushNotificationService>();
        var mail = Substitute.For<IEmailSender>();
        mail.IsConfigured.Returns(true);
        h.ActingUser = s.WallAdmin;

        var report = await ModerationScenario.Reports(h, push, mail).FileAsync(ModerationScenario.About(s.CommentId, note: "  mean  "));

        Assert.Equal(("rude words", "mean", s.Member.Id, h.WallId), (report.Snapshot, report.Note, report.TargetUserId, report.WallId));
        Assert.False(report.AppAdminsOnly);

        // The reporter (an admin here) and the person reported are told nothing; the owner and the app admin are.
        await push.Received(1).NotifyContentReportedAsync(
            h.WallId,
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { h.Owner.Id })),
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { s.AppAdmin.Id })));
        await mail.Received(1).SendAsync(BlocwerkContact.Email, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    /// <summary>The report is stored by then, and sending it again would tell nobody.</summary>
    [Fact]
    public async Task TheAdminsAreTold_AlsoWhenTheReportersConnectionBreaksOffAfterTheReportIsStored()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        using var connection = new CancellationTokenSource();
        var push = Substitute.For<IPushNotificationService>();
        push.WhenForAnyArgs(p => p.NotifyContentReportedAsync(default, default!, default!)).Do(_ => connection.Cancel());
        var mail = Substitute.For<IEmailSender>();
        mail.IsConfigured.Returns(true);
        h.ActingUser = s.WallAdmin;

        await ModerationScenario.Reports(h, push, mail).FileAsync(ModerationScenario.About(s.CommentId), connection.Token);

        await mail.Received(1).SendAsync(
            BlocwerkContact.Email, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Is<CancellationToken>(ct => !ct.IsCancellationRequested));
    }

    [Fact]
    public async Task AReportAboutAWallAdmin_GoesToTheAppAdminsOnly()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var adminComment = await CommentByAsync(h, s.BoulderId, s.WallAdmin.Id);
        var push = Substitute.For<IPushNotificationService>();
        h.ActingUser = s.Member;

        var report = await ModerationScenario.Reports(h, push).FileAsync(ModerationScenario.About(adminComment));

        Assert.True(report.AppAdminsOnly);
        await push.Received(1).NotifyContentReportedAsync(
            h.WallId,
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 0),
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { s.AppAdmin.Id })));

        // Not in the wall's queue, so the person reported never reads it; in the app admins' queue.
        h.ActingUser = s.WallAdmin;
        Assert.Empty(await ModerationScenario.Reports(h).ListAsync(h.WallId, openOnly: true));
        h.ActingUser = s.AppAdmin;
        Assert.Single(await ModerationScenario.Reports(h).ListAsync(null, openOnly: true));
    }

    [Fact]
    public async Task WallAdmins_NeverSeeTheReporter_AppAdminsDo()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = h.Owner;
        await ModerationScenario.Reports(h).FileAsync(ModerationScenario.About(s.CommentId));

        h.ActingUser = s.WallAdmin;
        var forWall = Assert.Single(await ModerationScenario.Reports(h).ListAsync(h.WallId, openOnly: true));
        h.ActingUser = s.AppAdmin;
        var forApp = Assert.Single(await ModerationScenario.Reports(h).ListAsync(null, openOnly: true));

        Assert.Equal((null, null), (forWall.ReporterId, forWall.ReporterName));
        Assert.Equal((h.Owner.Id, "Owner"), (forApp.ReporterId, forApp.ReporterName));
        Assert.Equal(("member@test", "rude words"), (forWall.TargetUserName, forWall.Snapshot));
    }

    [Fact]
    public async Task OwnContent_SomethingNotVisible_AndTheDemoWall_CannotBeReported()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var reports = ModerationScenario.Reports(h);

        h.ActingUser = s.Member;
        var own = await Assert.ThrowsAsync<UserFacingException>(() => reports.FileAsync(ModerationScenario.About(s.CommentId)));
        Assert.Equal(ContentReportService.OwnContentMessage, own.Message);

        // A wall the reporter is not a member of reads as missing, an app admin included.
        await AssertNotFoundAsync(() => reports.FileAsync(ModerationScenario.About(s.OtherCommentId)));
        h.ActingUser = s.AppAdmin;
        await AssertNotFoundAsync(() => reports.FileAsync(ModerationScenario.About(s.CommentId)));

        // The demo wall has no members, so nobody signed in sees anything there to report.
        await using (var db = h.CreateContext())
        {
            await db.Walls.Where(w => w.Id == h.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsDemo, true));
            await db.WallMembers.Where(m => m.WallId == h.WallId).ExecuteDeleteAsync();
        }

        h.ActingUser = s.Member;
        await AssertNotFoundAsync(() => reports.FileAsync(ModerationScenario.About(s.CommentId)));
        Assert.Equal(0, await CountAsync(h));
    }

    [Fact]
    public async Task APersonReport_NeedsAWallTheyShare_AndBadRequestsAreRefused()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var reports = ModerationScenario.Reports(h);
        h.ActingUser = s.Member;

        var person = await reports.FileAsync(new ContentReportRequest(ReportTargetKind.Person, s.WallAdmin.Id, h.WallId, ReportReason.Other, null));
        Assert.Equal(("wall-admin@test", true), (person.Snapshot, person.AppAdminsOnly));

        await AssertNotFoundAsync(() => reports.FileAsync(new ContentReportRequest(ReportTargetKind.Person, s.WallAdmin.Id, null, ReportReason.Other, null)));
        await AssertNotFoundAsync(() => reports.FileAsync(new ContentReportRequest(ReportTargetKind.Person, s.AppAdmin.Id, h.WallId, ReportReason.Other, null)));
        await Assert.ThrowsAsync<UserFacingException>(() => reports.FileAsync(ModerationScenario.About(s.CommentId, note: new string('x', 501))));
        await Assert.ThrowsAsync<UserFacingException>(() => reports.FileAsync(ModerationScenario.About(s.CommentId, reason: (ReportReason)99)));
    }

    [Fact]
    public async Task AGuestMayReport_TheSameReportTwiceIsOne_AndTheDailyLimitHolds()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var guest = await h.AddMemberAsync("guest@test", WallRole.Guest);
        var reports = ModerationScenario.Reports(h);
        h.ActingUser = guest;

        var first = await reports.FileAsync(ModerationScenario.About(s.CommentId));
        var again = await reports.FileAsync(ModerationScenario.About(s.CommentId, ReportReason.Spam));
        Assert.Equal(first.Id, again.Id);

        await using (var db = h.CreateContext())
        {
            db.ContentReports.AddRange(Enumerable.Range(1, ContentReportService.DailyLimit - 1).Select(_ => new ContentReport
            {
                ReporterId = guest.Id, WallId = h.WallId, TargetKind = ReportTargetKind.Boulder, TargetId = Guid.NewGuid(),
            }));
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<ContentReportLimitException>(
            () => reports.FileAsync(new ContentReportRequest(ReportTargetKind.Boulder, s.BoulderId, null, ReportReason.Spam, null)));
        Assert.Equal(ContentReportService.DailyLimit, await CountAsync(h));
    }

    [Fact]
    public async Task Blocks_DoNotUseUpTheDailyLimit()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = h.Owner;
        await using (var db = h.CreateContext())
        {
            db.ContentReports.AddRange(Enumerable.Range(1, ContentReportService.DailyLimit).Select(_ => new ContentReport
            {
                ReporterId = h.Owner.Id, WallId = h.WallId, TargetKind = ReportTargetKind.Person, TargetId = Guid.NewGuid(),
                Reason = ReportReason.Blocked, AppAdminsOnly = true,
            }));
            await db.SaveChangesAsync();
        }

        var report = await ModerationScenario.Reports(h).FileAsync(ModerationScenario.About(s.CommentId));

        Assert.Equal(ReportReason.Offensive, report.Reason);
    }

    internal static async Task<Guid> CommentByAsync(WallTestHarness h, Guid boulderId, Guid userId)
    {
        await using var db = h.CreateContext();
        var comment = new BoulderComment { BoulderId = boulderId, UserId = userId, Text = "by " + userId };
        db.BoulderComments.Add(comment);
        await db.SaveChangesAsync();
        return comment.Id;
    }

    private static async Task AssertNotFoundAsync(Func<Task> act) =>
        Assert.Equal("Content not found", (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message);

    private static async Task<int> CountAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.ContentReports.CountAsync();
    }
}
