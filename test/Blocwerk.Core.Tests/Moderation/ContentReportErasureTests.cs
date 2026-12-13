// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>Erasing an account keeps the reports for the moderation history but not the personal text on them.</summary>
public sealed class ContentReportErasureTests
{
    [Fact]
    public async Task ErasingTheReportedPerson_BlanksTheirNameInTheSnapshot_TheCommentTextStaysLikeTheComment()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = h.Owner;
        var reports = ModerationScenario.Reports(h);
        var aboutPerson = await reports.FileAsync(new ContentReportRequest(ReportTargetKind.Person, s.Member.Id, h.WallId, ReportReason.Offensive, null));
        var aboutComment = await reports.FileAsync(ModerationScenario.About(s.CommentId));
        Assert.Equal("member@test", aboutPerson.Snapshot);

        await EraseAsync(h, s.Member);

        await using var db = h.CreateContext();
        var rows = await db.ContentReports.IgnoreQueryFilters().ToDictionaryAsync(r => r.Id);
        Assert.Null(rows[aboutPerson.Id].Snapshot);
        Assert.Equal("rude words", rows[aboutComment.Id].Snapshot);
        Assert.Equal(s.Member.Id, rows[aboutPerson.Id].TargetUserId);
    }

    [Fact]
    public async Task ErasingTheReporter_BlanksTheirNote_TheReportStaysForTheModerationHistory()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var ownersComment = await ContentReportFilingTests.CommentByAsync(h, s.BoulderId, h.Owner.Id);
        h.ActingUser = s.Member;
        var report = await ModerationScenario.Reports(h).FileAsync(ModerationScenario.About(ownersComment, note: "I am Anna, he was rude"));
        h.ActingUser = h.Owner;
        var othersNote = await ModerationScenario.Reports(h).FileAsync(ModerationScenario.About(s.CommentId, note: "keep me"));

        await EraseAsync(h, s.Member);

        await using var db = h.CreateContext();
        var row = await db.ContentReports.IgnoreQueryFilters().SingleAsync(r => r.Id == report.Id);
        Assert.Equal((null, s.Member.Id, ReportStatus.Open), (row.Note, row.ReporterId, row.Status));
        Assert.Equal("keep me", (await db.ContentReports.IgnoreQueryFilters().SingleAsync(r => r.Id == othersNote.Id)).Note);

        // App admins see the placeholder, not the person.
        h.ActingUser = s.AppAdmin;
        var view = (await ModerationScenario.Reports(h).ListAsync(null, openOnly: true)).Single(v => v.Id == report.Id);
        Assert.NotEqual("member@test", view.ReporterName);
    }

    [Fact]
    public async Task ErasingTheAuthor_BlanksTheSnapshotOfACommentAReportAlreadyRemoved()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var kept = await ContentReportFilingTests.CommentByAsync(h, s.BoulderId, s.Member.Id);
        h.ActingUser = h.Owner;
        var reports = ModerationScenario.Reports(h);
        var removed = await reports.FileAsync(ModerationScenario.About(s.CommentId));
        var open = await reports.FileAsync(ModerationScenario.About(kept));
        h.ActingUser = s.WallAdmin;
        await reports.RemoveAsync(h.WallId, removed.Id);

        await EraseAsync(h, s.Member);

        await using var db = h.CreateContext();
        var rows = await db.ContentReports.IgnoreQueryFilters().ToDictionaryAsync(r => r.Id);
        Assert.Equal((ReportStatus.Removed, (string?)null), (rows[removed.Id].Status, rows[removed.Id].Snapshot));
        Assert.Equal(open.Snapshot, rows[open.Id].Snapshot);
        Assert.NotNull(rows[open.Id].Snapshot);
    }

    [Fact]
    public async Task ErasingTheUploader_BlanksTheClipsFileNameInTheSnapshot()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = s.Member;
        var clip = await h.BetaVideoService.AddVideoAsync(s.BoulderId, [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70], "video/mp4", null, "member.mp4");
        h.ActingUser = h.Owner;
        var report = await ModerationScenario.Reports(h).FileAsync(
            new ContentReportRequest(ReportTargetKind.BetaVideo, clip.Id, null, ReportReason.Offensive, null));
        Assert.Equal("member.mp4", report.Snapshot);

        await EraseAsync(h, s.Member);

        await using var db = h.CreateContext();
        var row = await db.ContentReports.IgnoreQueryFilters().SingleAsync(r => r.Id == report.Id);
        Assert.Equal((null, s.Member.Id), (row.Snapshot, row.TargetUserId));
    }

    private static async Task EraseAsync(WallTestHarness h, Entities.User user)
    {
        h.ActingUser = user;
        Assert.True(await DeletionFixture.CreateService(h, Substitute.For<IBetaVideoStorage>()).DeleteAsync(user.Id));
    }
}
