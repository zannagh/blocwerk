// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// What the web report queues and the boulder page's delete buttons rest on: the open counts per queue, a wall admin
/// acting only on their own wall's reports, the reports a member's removal settles, and who sees a delete button.
/// </summary>
public sealed class ReportQueueTests
{
    [Fact]
    public async Task TheOpenCounts_FollowTheQueues_AndAWallAdminActsOnTheirOwnWallOnly()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var reports = ModerationScenario.Reports(h);
        h.ActingUser = s.WallAdmin;
        var onOtherWall = await reports.FileAsync(ModerationScenario.About(s.OtherCommentId));
        h.ActingUser = h.Owner;
        var onThisWall = await reports.FileAsync(ModerationScenario.About(s.CommentId));

        h.ActingUser = s.WallAdmin;
        Assert.Equal(1, await reports.CountOpenAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => reports.CountOpenAsync(s.OtherWallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => reports.CountOpenAsync(null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => reports.DismissAsync(h.WallId, onOtherWall.Id));

        var dismissed = await reports.DismissAsync(h.WallId, onThisWall.Id);
        Assert.Equal(ReportStatus.Dismissed, dismissed.Status);
        Assert.Null(dismissed.ReporterName);
        Assert.Equal(0, await reports.CountOpenAsync(h.WallId));

        h.ActingUser = s.AppAdmin;
        Assert.Equal(1, await reports.CountOpenAsync(null));
    }

    [Fact]
    public void RemovingAMember_SettlesTheOpenReportsAboutThemAndTheirBoulders_NotTheirContent()
    {
        var member = Guid.NewGuid();
        var views = new[]
        {
            View(ReportTargetKind.Person, member, ReportStatus.Open),
            View(ReportTargetKind.Boulder, member, ReportStatus.Open),
            View(ReportTargetKind.Comment, member, ReportStatus.Open),
            View(ReportTargetKind.Person, member, ReportStatus.Dismissed),
            View(ReportTargetKind.Person, Guid.NewGuid(), ReportStatus.Open),
        };

        var settled = ReportQueue.ClosedByRemoval(views, member);

        Assert.Equal([views[0].Id, views[1].Id], settled.Select(r => r.Id));
    }

    [Fact]
    public void TheDeleteButton_ShowsOnAnyonesItemForAModerator_AndOnOwnItemsOtherwise()
    {
        var me = Guid.NewGuid();
        var someone = Guid.NewGuid();

        Assert.True(DeleteButtons.IsModerator(isWallAdmin: true, IdentityRole.User, isKiosk: true));
        Assert.True(DeleteButtons.IsModerator(isWallAdmin: false, IdentityRole.Admin, isKiosk: false));
        Assert.False(DeleteButtons.IsModerator(isWallAdmin: false, IdentityRole.Admin, isKiosk: true));
        Assert.False(DeleteButtons.IsModerator(isWallAdmin: false, IdentityRole.User, isKiosk: false));

        Assert.True(DeleteButtons.Shows(me, someone, readOnly: false, canModerate: true));
        Assert.True(DeleteButtons.Shows(me, someone, readOnly: true, canModerate: true));
        Assert.True(DeleteButtons.Shows(me, null, readOnly: false, canModerate: true));
        Assert.True(DeleteButtons.Shows(me, me, readOnly: false, canModerate: false));
        Assert.False(DeleteButtons.Shows(me, me, readOnly: true, canModerate: false));
        Assert.False(DeleteButtons.Shows(me, someone, readOnly: false, canModerate: false));
        Assert.False(DeleteButtons.Shows(Guid.Empty, someone, readOnly: false, canModerate: true));
    }

    [Fact]
    public void TheOpenCount_ReadsAsANumber() => Assert.Equal("3 open", ReportText.OpenCount(3));

    private static ContentReportView View(ReportTargetKind kind, Guid targetUser, ReportStatus status) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Wall", kind, Guid.NewGuid(), targetUser, "Member", ReportReason.Offensive,
            null, null, status, DateTimeOffset.UtcNow, null, null, null);
}
