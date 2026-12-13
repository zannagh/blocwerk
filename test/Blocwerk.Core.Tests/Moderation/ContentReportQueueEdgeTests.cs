// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// The queues when roles change after a report was filed: a member promoted to wall admin never handles a report about
/// themselves, nor does a reported app admin, and an app admin who is a guest of the wall still moderates it.
/// </summary>
public sealed class ContentReportQueueEdgeTests
{
    [Fact]
    public async Task AReportedMember_PromotedToWallAdmin_NeitherSeesNorHandlesTheReport()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = h.Owner;
        var report = await ModerationScenario.Reports(h).FileAsync(ModerationScenario.About(s.CommentId));
        Assert.False(report.AppAdminsOnly);
        await SetRoleAsync(h, s.Member.Id, WallRole.Admin);

        h.ActingUser = s.Member;
        var reports = ModerationScenario.Reports(h);
        Assert.Empty(await reports.ListAsync(h.WallId, openOnly: false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => reports.DismissAsync(h.WallId, report.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => reports.RemoveAsync(h.WallId, report.Id));

        // Every other admin of the wall still has it.
        h.ActingUser = s.WallAdmin;
        Assert.Single(await ModerationScenario.Reports(h).ListAsync(h.WallId, openOnly: true));
    }

    [Fact]
    public async Task AnAppAdminWhoIsAGuestOfTheWall_StillDismissesAndRemoves()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = h.Owner;
        var dismissed = await ModerationScenario.Reports(h).FileAsync(ModerationScenario.About(s.CommentId));
        var ownersComment = await ContentReportFilingTests.CommentByAsync(h, s.BoulderId, h.Owner.Id);
        h.ActingUser = s.Member;
        var removed = await ModerationScenario.Reports(h).FileAsync(ModerationScenario.About(ownersComment));
        await using (var db = h.CreateContext())
        {
            db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = s.AppAdmin.Id, Role = WallRole.Guest });
            await db.SaveChangesAsync();
        }

        h.ActingUser = s.AppAdmin;
        var reports = ModerationScenario.Reports(h);
        Assert.Equal(ReportStatus.Dismissed, (await reports.DismissAsync(null, dismissed.Id)).Status);
        Assert.Equal(ReportStatus.Removed, (await reports.RemoveAsync(null, removed.Id)).Status);

        // Still a guest everywhere else: their own write on the wall is refused.
        await Assert.ThrowsAsync<GuestReadOnlyException>(() => ModerationScenario.Comments(h).AddCommentAsync(s.BoulderId, "hi"));
        await using var check = h.CreateContext();
        Assert.False(await check.BoulderComments.IgnoreQueryFilters().AnyAsync(c => c.Id == ownersComment));
    }

    [Fact]
    public async Task AReportedAppAdmin_NeitherSeesNorHandlesTheReport_AnotherAppAdminDoes()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var second = new User { Identifier = "second-app-admin@test", DisplayName = "Second", Role = IdentityRole.Admin };
        await using (var db = h.CreateContext())
        {
            db.Users.Add(second);
            db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = s.AppAdmin.Id, Role = WallRole.Member });
            await db.SaveChangesAsync();
        }

        h.ActingUser = s.Member;
        var report = await ModerationScenario.Reports(h).FileAsync(
            new ContentReportRequest(ReportTargetKind.Person, s.AppAdmin.Id, h.WallId, ReportReason.Spam, null));

        h.ActingUser = s.AppAdmin;
        var reports = ModerationScenario.Reports(h);
        Assert.DoesNotContain(await reports.ListAsync(null, openOnly: false), v => v.Id == report.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => reports.DismissAsync(null, report.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => reports.RemoveAsync(null, report.Id));

        h.ActingUser = second;
        Assert.Equal(ReportStatus.Dismissed, (await ModerationScenario.Reports(h).DismissAsync(null, report.Id)).Status);
    }

    private static async Task SetRoleAsync(WallTestHarness h, Guid userId, WallRole role)
    {
        await using var db = h.CreateContext();
        await db.WallMembers.IgnoreQueryFilters()
            .Where(m => m.WallId == h.WallId && m.UserId == userId)
            .ExecuteUpdateAsync(x => x.SetProperty(m => m.Role, role));
    }
}
