// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// Who may remove other people's comments, clips and photos (wall admins on their wall, app admins anywhere), and the
/// queues' dismiss and remove.
/// </summary>
public sealed class ModerationRemovalTests
{
    private static readonly byte[] Clip = [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70];

    [Fact]
    public async Task AWallAdmin_DeletesAnyCommentOnTheirWall_ButNotOnAWallWhereTheyAreAMember()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var comments = ModerationScenario.Comments(h);

        h.ActingUser = s.WallAdmin;
        await comments.DeleteCommentAsync(s.CommentId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => comments.DeleteCommentAsync(s.OtherCommentId));

        Assert.False(await ExistsAsync(h, s.CommentId));
        Assert.True(await ExistsAsync(h, s.OtherCommentId));
    }

    [Fact]
    public async Task AMember_CannotDeleteSomeoneElsesComment_AnAppAdminCan()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var ownersComment = await ContentReportFilingTests.CommentByAsync(h, s.BoulderId, h.Owner.Id);
        var comments = ModerationScenario.Comments(h);

        h.ActingUser = s.Member;
        await Assert.ThrowsAsync<InvalidOperationException>(() => comments.DeleteCommentAsync(ownersComment));
        Assert.True(await ExistsAsync(h, ownersComment));

        h.ActingUser = s.AppAdmin;
        await comments.DeleteCommentAsync(s.OtherCommentId);
        Assert.False(await ExistsAsync(h, s.OtherCommentId));
    }

    [Fact]
    public async Task AWallAdmin_DeletesAMembersBetaVideo_AMemberCannotDeleteTheAdmins()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = s.Member;
        var members = await h.BetaVideoService.AddVideoAsync(s.BoulderId, Clip, "video/mp4", null, "member.mp4");
        h.ActingUser = h.Owner;
        var owners = await h.BetaVideoService.AddVideoAsync(s.BoulderId, Clip, "video/mp4", null, "owner.mp4");

        h.ActingUser = s.Member;
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.BetaVideoService.DeleteVideoAsync(owners.Id));
        h.ActingUser = s.WallAdmin;
        await h.BetaVideoService.DeleteVideoAsync(members.Id);

        Assert.Equal([owners.Id], (await h.BetaVideoService.GetVideosAsync(s.BoulderId)).Select(v => v.Id));
    }

    [Fact]
    public async Task Remove_DeletesTheComment_AndClosesEveryOpenReportOnIt_DismissClosesOne()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var guest = await h.AddMemberAsync("guest@test", WallRole.Guest);
        var reports = ModerationScenario.Reports(h);
        h.ActingUser = h.Owner;
        var first = await reports.FileAsync(ModerationScenario.About(s.CommentId));
        h.ActingUser = guest;
        var second = await reports.FileAsync(ModerationScenario.About(s.CommentId));
        var person = await reports.FileAsync(new ContentReportRequest(ReportTargetKind.Person, s.Member.Id, h.WallId, ReportReason.Spam, null));

        h.ActingUser = s.WallAdmin;
        var removed = await reports.RemoveAsync(h.WallId, first.Id);
        var dismissed = await reports.DismissAsync(h.WallId, person.Id);

        Assert.Equal((ReportStatus.Removed, ReportStatus.Dismissed), (removed.Status, dismissed.Status));
        Assert.False(await ExistsAsync(h, s.CommentId));
        await using var db = h.CreateContext();
        var rows = await db.ContentReports.ToDictionaryAsync(r => r.Id);
        Assert.Equal((ReportStatus.Removed, s.WallAdmin.Id), (rows[second.Id].Status, rows[second.Id].HandledById));
        Assert.Empty(await reports.ListAsync(h.WallId, openOnly: true));
        Assert.Equal(3, (await reports.ListAsync(h.WallId, openOnly: false)).Count);
    }

    [Fact]
    public async Task AnAppAdmin_RemovesAReportedGalleryPhoto_OnAWallTheyAreNotAMemberOf()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var image = new WallImage { WallId = h.WallId, StoragePath = "gone.jpg", ContentType = "image/jpeg", Caption = "rude" };
        await using (var db = h.CreateContext())
        {
            db.WallImages.Add(image);
            await db.SaveChangesAsync();
        }

        h.ActingUser = s.Member;
        var reports = ModerationScenario.Reports(h);
        var report = await reports.FileAsync(new ContentReportRequest(ReportTargetKind.GalleryImage, image.Id, null, ReportReason.Sexual, null));

        h.ActingUser = s.AppAdmin;
        await reports.RemoveAsync(null, report.Id);

        await using var check = h.CreateContext();
        Assert.False(await check.WallImages.AnyAsync(i => i.Id == image.Id));
    }

    [Fact]
    public async Task AnAppAdminWhoIsAGuestOfTheWall_DeletesAClipAndAPhoto()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = s.Member;
        var clip = await h.BetaVideoService.AddVideoAsync(s.BoulderId, Clip, "video/mp4", null, "member.mp4");
        var image = new WallImage { WallId = h.WallId, StoragePath = "guest.jpg", ContentType = "image/jpeg", Caption = "rude" };
        await using (var db = h.CreateContext())
        {
            db.WallImages.Add(image);
            db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = s.AppAdmin.Id, Role = WallRole.Guest });
            await db.SaveChangesAsync();
        }

        // As in the app, every context of the session knows its user, so the guest guard applies to the photo's delete.
        h.ActingUser = s.AppAdmin;
        var images = new WallImageService(new SessionUserContextFactory(h), h.WallImageStorage, NullLogger<WallImageService>.Instance);
        await h.BetaVideoService.DeleteVideoAsync(clip.Id);
        await images.DeleteImageAsync(image.Id, s.AppAdmin.Id);

        await using var check = h.CreateContext();
        Assert.False(await check.BetaVideos.IgnoreQueryFilters().AnyAsync(v => v.Id == clip.Id));
        Assert.False(await check.WallImages.IgnoreQueryFilters().AnyAsync(i => i.Id == image.Id));
    }

    [Fact]
    public async Task TheQueues_AreForTheirAdminsOnly()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var reports = ModerationScenario.Reports(h);
        h.ActingUser = s.WallAdmin;
        var onOtherWall = await reports.FileAsync(ModerationScenario.About(s.OtherCommentId));
        h.ActingUser = s.Member;
        var onThisWall = await reports.FileAsync(new ContentReportRequest(ReportTargetKind.Boulder, s.BoulderId, null, ReportReason.Spam, null));

        // A plain member has no queue; a wall admin none on a wall where they are a member, and cannot reach another
        // wall's report through their own wall; nobody but an app admin has the installation's queue.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => reports.ListAsync(h.WallId, openOnly: true));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => reports.DismissAsync(h.WallId, onThisWall.Id));
        h.ActingUser = s.WallAdmin;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => reports.ListAsync(s.OtherWallId, openOnly: true));
        var crossed = await Assert.ThrowsAsync<InvalidOperationException>(() => reports.RemoveAsync(h.WallId, onOtherWall.Id));
        Assert.Equal(ContentReportService.ReportNotFoundMessage, crossed.Message);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => reports.ListAsync(null, openOnly: true));

        Assert.True(await ExistsAsync(h, s.OtherCommentId));
        h.ActingUser = s.AppAdmin;
        Assert.Equal(2, (await reports.ListAsync(null, openOnly: true)).Count);
    }

    private static async Task<bool> ExistsAsync(WallTestHarness h, Guid commentId)
    {
        await using var db = h.CreateContext();
        return await db.BoulderComments.AnyAsync(c => c.Id == commentId);
    }
}
