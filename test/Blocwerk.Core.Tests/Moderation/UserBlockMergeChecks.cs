// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// The checks of blocks and account merges, run on SQLite and on PostgreSQL. In the <see cref="ModerationScenario"/> the
/// member is the merge's source and the wall admin its target.
/// </summary>
internal static class UserBlockMergeChecks
{
    /// <summary>Blocks follow the merge both ways; a pair the target has stays single; a block between the two goes.</summary>
    public static async Task BlocksFollowTheMergeBothWays(WallTestHarness h)
    {
        var s = await ModerationScenario.SeedAsync(h);
        var (source, target, third, owner) = (s.Member.Id, s.WallAdmin.Id, s.AppAdmin.Id, h.Owner.Id);
        await AddBlocksAsync(h, (owner, source), (owner, target), (source, third), (target, third), (target, source), (third, source));

        await Merge(h.DbContextFactory).MergeUsersAsync(source, target);

        await using var db = h.CreateContext();
        var pairs = await db.UserBlocks.Select(b => new { b.BlockerId, b.BlockedId }).ToListAsync();
        Assert.Equal(
            new[] { (owner, target), (target, third), (third, target) }.Order(),
            pairs.Select(p => (p.BlockerId, p.BlockedId)).Order());
    }

    /// <summary>
    /// The target blocked the source and links the source's sign-in from its own session: the merge still moves every
    /// row of the source, so its removal is not refused by the clip's foreign key.
    /// </summary>
    public static async Task AMergeByATargetWhoBlockedTheSource_MovesTheSourcesRows(WallTestHarness h)
    {
        var s = await ModerationScenario.SeedAsync(h);
        var (source, target) = (s.Member.Id, s.WallAdmin.Id);
        Guid videoId;
        await using (var seed = h.CreateContext())
        {
            var video = new BetaVideo { BoulderId = s.BoulderId, UploadedByUserId = source, ContentType = "video/mp4" };
            seed.BetaVideos.Add(video);
            seed.ActivityLog.Add(new ActivityLogEntry { WallId = h.WallId, BoulderId = s.BoulderId, UserId = source, Type = ActivityType.CommentAdded });
            await seed.SaveChangesAsync();
            videoId = video.Id;
        }

        await AddBlocksAsync(h, (target, source));
        h.ActingUser = s.WallAdmin;

        await Merge(new SessionUserContextFactory(h)).MergeUsersAsync(source, target);

        await using var db = h.CreateContext();
        Assert.False(await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == source));
        Assert.Equal(target, (await db.BetaVideos.IgnoreQueryFilters().SingleAsync(v => v.Id == videoId)).UploadedByUserId);
        Assert.Equal(target, (await db.BoulderComments.IgnoreQueryFilters().SingleAsync(c => c.Id == s.CommentId)).UserId);
        Assert.False(await db.ActivityLog.IgnoreQueryFilters().AnyAsync(a => a.UserId == source));
        Assert.Empty(await db.UserBlocks.ToListAsync());
    }

    /// <summary>The filter hides a blocked person's rows from the blocker's session only, and never from a job.</summary>
    public static async Task TheFilter_HidesFromTheBlockerOnly_AndNeverFromAJob(WallTestHarness h)
    {
        var s = await ModerationScenario.SeedAsync(h);
        await AddBlocksAsync(h, (h.Owner.Id, s.Member.Id));
        var sessions = new SessionUserContextFactory(h);

        h.ActingUser = h.Owner;
        await using (var blocker = sessions.CreateDbContext())
        {
            Assert.False(await blocker.BoulderComments.AnyAsync(c => c.Id == s.CommentId));
            blocker.ShowHiddenAccounts = true;
            Assert.True(await blocker.BoulderComments.AnyAsync(c => c.Id == s.CommentId));
        }

        h.ActingUser = s.WallAdmin;
        await using var other = sessions.CreateDbContext();
        Assert.True(await other.BoulderComments.AnyAsync(c => c.Id == s.CommentId));
    }

    private static AccountMergeService Merge(IDbContextFactory<Data.BlocwerkDbContext> contexts) =>
        new(contexts, NullLogger<AccountMergeService>.Instance);

    private static async Task AddBlocksAsync(WallTestHarness h, params (Guid Blocker, Guid Blocked)[] pairs)
    {
        await using var db = h.CreateContext();
        db.UserBlocks.AddRange(pairs.Select(p => new UserBlock { BlockerId = p.Blocker, BlockedId = p.Blocked }));
        await db.SaveChangesAsync();
    }
}
