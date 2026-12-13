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

    private static async Task EraseAsync(WallTestHarness h, Entities.User user)
    {
        h.ActingUser = user;
        Assert.True(await DeletionFixture.CreateService(h, Substitute.For<IBetaVideoStorage>()).DeleteAsync(user.Id));
    }
}
