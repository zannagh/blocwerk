// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Which rows of "what went on lately" a guest of a public wall is shown, and when an open page drops one.</summary>
public sealed class GuestActivityRowsTests
{
    private static readonly DateTimeOffset Yesterday = DateTimeOffset.UtcNow.AddDays(-1);

    /// <summary>Whoever turned sharing on before was told about names, comments and clips, not about climbs.</summary>
    [Fact]
    public async Task AClimbOfWhoeverShares_ShowsOnlyIfItWasLoggedSinceTheStart_AndWithoutAStartNever()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        await GuestKit.ClimbAsync(w, w.Sharing, now.AddDays(-8), now.AddDays(-8));
        await GuestKit.ClimbAsync(w, w.Sharing, now.AddDays(-6), now.AddDays(-1));

        var without = (await GuestKit.PeopleAsync(w)).Activity;
        await GuestKit.ShowCommentsFromAsync(w, now.AddDays(-3));
        var rows = (await GuestKit.PeopleAsync(w)).Activity;

        Assert.Empty(without);
        Assert.Equal(DateOnly.FromDateTime(now.UtcDateTime.AddDays(-6)), Assert.Single(rows).On);
    }

    /// <summary>A wall page shows only that somebody commented or added a clip, and drops that too.</summary>
    [Theory]
    [InlineData(ReportTargetKind.Comment, true)]
    [InlineData(ReportTargetKind.Comment, false)]
    [InlineData(ReportTargetKind.BetaVideo, true)]
    [InlineData(ReportTargetKind.BetaVideo, false)]
    public async Task AnOpenWallPage_DropsTheRowOfACommentOrClip_ThatIsReportedOrRemoved(ReportTargetKind kind, bool reported)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var type = kind == ReportTargetKind.Comment ? ActivityType.CommentAdded : ActivityType.BetaVideoUploaded;
        var target = kind == ReportTargetKind.BetaVideo ? await w.VideoAsync(w.Sharing) : Guid.NewGuid();
        await using (var db = w.Harness.CreateContext())
        {
            if (kind == ReportTargetKind.Comment)
            {
                db.Add(new BoulderComment { Id = target, BoulderId = w.BoulderId, UserId = w.Sharing.Id, Text = "words", CreatedAt = Yesterday });
            }

            db.Add(new ActivityLogEntry { WallId = w.Harness.WallId, UserId = w.Sharing.Id, Type = type, BoulderId = w.BoulderId, Timestamp = Yesterday });
            await db.SaveChangesAsync();
        }

        var reader = GuestKit.Reader(w);
        var page = await reader.ReadAsync(w.Harness.WallId);
        Assert.Contains(page!.People.Activity, a => a.Type == type);
        Assert.Equal(page.Stamp, await reader.StampAsync(w.Harness.WallId));

        await using (var db = w.Harness.CreateContext())
        {
            if (reported)
            {
                db.Add(new ContentReport { WallId = w.Harness.WallId, ReporterId = w.Hidden.Id, TargetUserId = w.Sharing.Id, TargetKind = kind, TargetId = target });
                await db.SaveChangesAsync();
            }
            else
            {
                await db.BoulderComments.Where(c => c.Id == target).ExecuteDeleteAsync();
                await db.BetaVideos.Where(v => v.Id == target).ExecuteDeleteAsync();
            }
        }

        Assert.NotEqual(page.Stamp, await reader.StampAsync(w.Harness.WallId));
        var next = await reader.ReadAsync(w.Harness.WallId);
        Assert.DoesNotContain(next!.People.Activity, a => a.Type == type);
        Assert.Equal(next.Stamp, await reader.StampAsync(w.Harness.WallId));
    }
}
