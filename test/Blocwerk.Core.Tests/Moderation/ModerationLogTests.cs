// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>What an admin removes leaves an entry in the wall's activity, without the name of whoever it was from.</summary>
public sealed class ModerationLogTests
{
    private static readonly byte[] Clip = [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70];

    [Fact]
    public async Task AnAdminsRemovals_AreLogged_WithTheAdminAndTheBoulder_AndNobodyElse()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = s.Member;
        var clip = await h.BetaVideoService.AddVideoAsync(s.BoulderId, Clip, "video/mp4", null, "member.mp4");

        h.ActingUser = s.WallAdmin;
        await ModerationScenario.Comments(h).DeleteCommentAsync(s.CommentId);
        await h.BetaVideoService.DeleteVideoAsync(clip.Id);

        var entries = await RemovalsAsync(h);
        Assert.Equal([ActivityType.CommentRemoved, ActivityType.BetaVideoRemoved], entries.Select(e => e.Type).Order());
        Assert.All(entries, e => Assert.Equal(
            (h.WallId, (Guid?)s.BoulderId, s.WallAdmin.Id, (Guid?)null, (string?)null), (e.WallId, e.BoulderId, e.UserId, e.SubjectUserId, e.Details)));
    }

    [Fact]
    public async Task RemovingOnesOwn_IsNotLogged()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        h.ActingUser = s.Member;
        var clip = await h.BetaVideoService.AddVideoAsync(s.BoulderId, Clip, "video/mp4", null, "member.mp4");

        await ModerationScenario.Comments(h).DeleteCommentAsync(s.CommentId);
        await h.BetaVideoService.DeleteVideoAsync(clip.Id);

        Assert.Empty(await RemovalsAsync(h));
    }

    /// <summary>As in the app, every context of the session knows its user, so the guest guard applies to the entry too.</summary>
    [Fact]
    public async Task AnAppAdminWhoIsAGuestOfTheWall_RemovesAComment_AndItIsLogged()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        await using (var db = h.CreateContext())
        {
            db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = s.AppAdmin.Id, Role = WallRole.Guest });
            await db.SaveChangesAsync();
        }

        h.ActingUser = s.AppAdmin;
        await ModerationScenario.Comments(h).DeleteCommentAsync(s.CommentId);

        Assert.Equal(s.AppAdmin.Id, Assert.Single(await RemovalsAsync(h)).UserId);
    }

    [Fact]
    public async Task MembersReadARemoval_AShareLinkViewerDoesNot()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Walls.Where(w => w.Id == h.WallId).ExecuteUpdateAsync(w => w.SetProperty(x => x.ShareToken, "share"));
        }

        h.ActingUser = s.WallAdmin;
        await ModerationScenario.Comments(h).DeleteCommentAsync(s.CommentId);
        h.ActingUser = s.Member;
        var log = new ActivityLogService(h.DbContextFactory, h.CurrentUser);

        Assert.Equal((1, 1), ((await log.GetWallActivityAsync(h.WallId)).TotalCount, (await log.GetBoulderActivityAsync(s.BoulderId)).TotalCount));
        Assert.Equal(
            (0, 0),
            ((await log.GetWallActivityAsync(h.WallId, shareToken: "share")).TotalCount, (await log.GetBoulderActivityAsync(s.BoulderId, shareToken: "share")).TotalCount));
    }

    private static async Task<List<ActivityLogEntry>> RemovalsAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.ActivityLog.AsNoTracking()
            .Where(a => a.Type == ActivityType.CommentRemoved || a.Type == ActivityType.BetaVideoRemoved)
            .ToListAsync();
    }
}
