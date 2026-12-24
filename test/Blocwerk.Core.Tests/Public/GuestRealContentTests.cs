// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Guests of a public wall see what really goes on there, and nobody by name who did not agree.</summary>
public sealed class GuestRealContentTests
{
    private static readonly DateTimeOffset Yesterday = DateTimeOffset.UtcNow.AddDays(-1);

    [Fact]
    public async Task OnePersonHasOneName_AsSetterCommenterAndClimber_OnTheWallAndOnTheBoulder()
    {
        using var w = await WorldAsync();
        var reader = GuestKit.Reader(w, visit: new GuestVisit(_ => 0));

        var wall = await reader.ReadAsync(w.Harness.WallId);
        var boulder = await reader.BoulderAsync(w.Harness.WallId, w.BoulderId);
        var back = await reader.ReadAsync(w.Harness.WallId);

        // Names are drawn anew for every visit. Drawn at random two visits can meet the same one, so these draw apart.
        var stranger = await GuestKit.Reader(w, visit: new GuestVisit(count => count - 1)).ReadAsync(w.Harness.WallId);

        var name = Assert.Single(boulder!.Comments).Author.Name;
        Assert.Equal(name, wall!.Credits[w.BoulderId]);
        Assert.Equal(name, back!.Credits[w.BoulderId]);
        Assert.All(wall.People.Activity.Concat(boulder.Activity), a => Assert.Equal(new GuestIdentity(name, true), a.Person));
        Assert.Contains(wall.People.Activity, a => a is { Type: ActivityType.AttemptLogged, Tick: AttemptType.Flash });
        Assert.NotEqual(name, stranger!.Credits[w.BoulderId]);
    }

    [Fact]
    public async Task TheFullPages_HoldNoIdNameHandleOrTimeOfWhoeverDoesNotShare_AndThePrerenderHoldsNoContent()
    {
        using var w = await WorldAsync();
        var nobody = VisitorContentWorld.Nobody();
        Guid[] ids;
        await using (var db = w.Harness.CreateContext())
        {
            ids = [.. await db.BoulderComments.Select(c => c.Id).ToListAsync(), .. await db.Attempts.Select(a => a.Id).ToListAsync(), .. await db.ActivityLog.Select(a => a.Id).ToListAsync(), w.Hidden.Id];
        }

        var wall = (await GuestPageRenderTests.RenderAsync<WallDetail>(w, nobody, GuestPageRenderTests.Route(w))).Html;
        var boulder = (await GuestPageRenderTests.RenderAsync<BoulderDetail>(w, nobody, GuestPageRenderTests.Route(w, w.BoulderId))).Html;
        var prerender = (await GuestPageRenderTests.RenderAsync<BoulderDetail>(w, nobody, GuestPageRenderTests.Route(w, w.BoulderId), interactive: false)).Html
            + (await GuestPageRenderTests.RenderAsync<WallDetail>(w, nobody, GuestPageRenderTests.Route(w), interactive: false)).Html;

        Assert.Contains("a real comment by", boulder, StringComparison.Ordinal);
        foreach (var html in new[] { wall, boulder })
        {
            Assert.All(ids, id => Assert.DoesNotContain(id.ToString(), html, StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(w.Hidden.DisplayName, html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(w.Hidden.UserName, html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<time", html, StringComparison.Ordinal);
            Assert.DoesNotContain("private-", html, StringComparison.Ordinal);
            Assert.DoesNotContain("ph-row", html, StringComparison.Ordinal);
            Assert.Contains(GuestNamePool.Last, n => html.Contains(n, StringComparison.Ordinal));
        }

        Assert.DoesNotContain("a real comment by", prerender, StringComparison.Ordinal);
        Assert.DoesNotContain(GuestNamePool.Last, n => prerender.Contains(n, StringComparison.Ordinal));
    }

    [Fact]
    public async Task CommentsFromBeforeTheStart_StayWithTheMembers_AndWithoutAStartAllOfThemDo()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await w.CommentAsync(w.Hidden, "old words");
        await w.CommentAsync(w.Sharing, "shared words");

        var without = await GuestKit.BoulderAsync(w);
        await GuestKit.ShowCommentsFromAsync(w, DateTimeOffset.UtcNow.AddSeconds(30));
        var before = await GuestKit.BoulderAsync(w);
        await using (var db = w.Harness.CreateContext())
        {
            await db.GuestContentStarts.ExecuteUpdateAsync(s => s.SetProperty(g => g.CommentsFrom, DateTimeOffset.UtcNow.AddDays(-1)));
        }

        var after = await GuestKit.BoulderAsync(w);

        Assert.Equal("shared words", Assert.Single(without.Comments).Text);
        Assert.Equal("shared words", Assert.Single(before.Comments).Text);
        Assert.Equal(["old words", "shared words"], after.Comments.Select(c => c.Text));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABlock_NeverRemovesAMadeUpName_SinceThatWouldTellWhoseItIs(bool viewerBlocks)
    {
        using var w = await WorldAsync();
        var viewer = await w.VisitorBlockingAsync(viewerBlocks ? w.Hidden : w.Sharing);
        await using (var db = w.Harness.CreateContext())
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = w.Hidden.Id, BlockedId = viewer.Id });
            await db.SaveChangesAsync();
        }

        var signedOut = await GuestKit.BoulderAsync(w);
        var signedIn = await GuestKit.BoulderAsync(w, viewer.Id);

        Assert.Equal((signedOut.Comments.Count, signedOut.Activity.Count), (signedIn.Comments.Count, signedIn.Activity.Count));
        Assert.Single(signedIn.Comments);
    }

    /// <summary>A guest who is watching must not learn who is at the wall right now.</summary>
    [Fact]
    public async Task AClimb_ShowsTheDayItWasClimbed_AndOfWhoeverDoesNotShareOnlyFromTheNextDayOn()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        await GuestKit.ShowCommentsFromAsync(w, now.AddDays(-3));
        await GuestKit.ClimbAsync(w, w.Hidden, now, now);
        await GuestKit.ClimbAsync(w, w.Hidden, now.AddDays(-9), now);
        await GuestKit.ClimbAsync(w, w.Hidden, now.AddDays(-5), now.AddDays(-1));
        await GuestKit.ClimbAsync(w, w.Sharing, now, now);

        var rows = (await GuestKit.PeopleAsync(w)).Activity;

        Assert.Equal(2, rows.Count);
        Assert.Equal(DateOnly.FromDateTime(now.UtcDateTime.AddDays(-5)), Assert.Single(rows, r => r.Person.MadeUp).On);
        Assert.Equal(DateOnly.FromDateTime(now.UtcDateTime), Assert.Single(rows, r => !r.Person.MadeUp).On);
    }

    [Fact]
    public async Task ARemovedComment_AndAClimbWithoutItsAttempt_LeaveNoRow()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await GuestKit.ShowCommentsFromAsync(w, Yesterday.AddDays(-3));
        await using (var db = w.Harness.CreateContext())
        {
            // The first comment was removed, the second one stands: only the second entry is backed by a comment.
            db.AddRange(
                new BoulderComment { BoulderId = w.BoulderId, UserId = w.Hidden.Id, Text = "still here", CreatedAt = Yesterday },
                Entry(w, ActivityType.CommentAdded, Yesterday.AddHours(-3)),
                Entry(w, ActivityType.CommentAdded, Yesterday),
                Entry(w, ActivityType.AttemptLogged, Yesterday));
            await db.SaveChangesAsync();
        }

        Assert.Equal(ActivityType.CommentAdded, Assert.Single((await GuestKit.PeopleAsync(w)).Activity).Type);
    }

    [Theory]
    [InlineData(ReportTargetKind.Comment)]
    [InlineData(ReportTargetKind.BetaVideo)]
    [InlineData(ReportTargetKind.Boulder)]
    public async Task ReportedContent_IsWithheld_UntilTheReportIsDecided(ReportTargetKind kind)
    {
        using var w = await WorldAsync();
        var clip = await w.VideoAsync(w.Sharing);
        Guid comment;
        await using (var db = w.Harness.CreateContext())
        {
            comment = (await db.BoulderComments.SingleAsync()).Id;
        }

        var report = new ContentReport
        {
            WallId = w.Harness.WallId, ReporterId = w.Sharing.Id, TargetKind = kind, TargetUserId = w.Hidden.Id,
            TargetId = kind switch { ReportTargetKind.Comment => comment, ReportTargetKind.BetaVideo => clip, _ => w.BoulderId },
        };
        await using (var db = w.Harness.CreateContext())
        {
            db.Add(report);
            await db.SaveChangesAsync();
        }

        var access = new PublicVideoAccess(w.Harness.RootContextFactory, new Data.PublicOnlyDbContextFactory(w.Harness.RootContextFactory, Core.Access.PublicWallsSwitch.On));
        var open = await GuestKit.BoulderAsync(w);
        var listed = (await GuestKit.Reader(w).ReadAsync(w.Harness.WallId))!.Wall.Boulders.Count;
        var watchable = await access.MayWatchAsync(clip);
        await using (var db = w.Harness.CreateContext())
        {
            await db.ContentReports.ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReportStatus.Dismissed));
        }

        var decided = await GuestKit.BoulderAsync(w);

        Assert.Equal(kind is ReportTargetKind.BetaVideo ? 1 : 0, open.Comments.Count);
        Assert.Equal(kind is ReportTargetKind.Comment ? 1 : 0, open.Videos.Count);
        Assert.Equal(kind is ReportTargetKind.Boulder ? 0 : 1, listed);
        Assert.Equal(kind is not ReportTargetKind.BetaVideo, watchable);
        Assert.Equal((1, 1), (decided.Comments.Count, decided.Videos.Count));
        Assert.True(await access.MayWatchAsync(clip));
    }

    /// <summary>The stamp is what an open page compares every few seconds: it changes with whatever must go, and with nothing else.</summary>
    [Theory]
    [InlineData("suspended", true)]
    [InlineData("left the wall", true)]
    [InlineData("comment removed", true)]
    [InlineData("comment reported", true)]
    [InlineData("another comment", false)]
    [InlineData("nothing", false)]
    public async Task AnOpenPage_IsToldWhenSomethingOnItMustGo_AndIsQuietAfterwards(string change, bool told)
    {
        using var w = await WorldAsync();
        var reader = GuestKit.Reader(w);
        var page = await reader.ReadAsync(w.Harness.WallId, w.BoulderId);
        await reader.BoulderAsync(w.Harness.WallId, w.BoulderId);
        Assert.Equal(page!.Stamp, await reader.StampAsync(w.Harness.WallId));

        await ChangeAsync(w, change);

        Assert.Equal(told, page.Stamp != await reader.StampAsync(w.Harness.WallId));
        var next = await reader.ReadAsync(w.Harness.WallId, w.BoulderId);
        var content = await reader.BoulderAsync(w.Harness.WallId, w.BoulderId);
        Assert.Equal(next!.Stamp, await reader.StampAsync(w.Harness.WallId));
        Assert.Equal(told ? 0 : change == "nothing" ? 1 : 2, content!.Comments.Count);
    }

    [Fact]
    public async Task WhoeverStopsSharing_IsGoneFromTheOpenVisit_AndFromEveryLaterOne()
    {
        using var w = await WorldAsync();
        await w.CommentAsync(w.Sharing, "from a sharer");
        var reader = GuestKit.Reader(w);
        await reader.ReadAsync(w.Harness.WallId, w.BoulderId);
        var before = await reader.BoulderAsync(w.Harness.WallId, w.BoulderId);
        await w.SetSharingAsync(w.Sharing.Id, false);

        await reader.ReadAsync(w.Harness.WallId, w.BoulderId);
        var after = await reader.BoulderAsync(w.Harness.WallId, w.BoulderId);
        var stranger = await GuestKit.BoulderAsync(w);

        Assert.Contains(before!.Comments, c => c.Text == "from a sharer" && !c.Author.MadeUp);
        Assert.DoesNotContain(after!.Comments, c => c.Text == "from a sharer");
        Assert.DoesNotContain(stranger.Comments, c => c.Text == "from a sharer");
    }

    [Fact]
    public async Task ASharersComment_NamesNobodyElse_AndTheProjectionCarriesNoId()
    {
        using var w = await WorldAsync();
        await w.CommentAsync(w.Sharing, "well done Theodora Lindqvist, and Theodora again");

        var content = await GuestKit.BoulderAsync(w);

        Assert.Equal($"well done {GuestTextCleaner.Someone}, and {GuestTextCleaner.Someone} again", content.Comments[1].Text);
        Assert.DoesNotContain(w.Hidden.Id.ToString(), JsonSerializer.Serialize(content), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Theodora", JsonSerializer.Serialize(content), StringComparison.OrdinalIgnoreCase);
    }

    // A member who does not share set the boulder, wrote on it and climbed it yesterday.
    private static async Task<VisitorContentWorld> WorldAsync()
    {
        var w = await VisitorContentWorld.CreateAsync();
        await GuestKit.ShowCommentsFromAsync(w, DateTimeOffset.UtcNow.AddDays(-3));
        await using (var db = w.Harness.CreateContext())
        {
            await db.Users.Where(u => u.Id == w.Hidden.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, "Theodora Lindqvist"));
            await db.Boulders.Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.CreatedByUserId, w.Hidden.Id));
            db.AddRange(
                new BoulderComment { BoulderId = w.BoulderId, UserId = w.Hidden.Id, Text = "a real comment by Theodora", CreatedAt = Yesterday },
                Entry(w, ActivityType.CommentAdded, Yesterday));
            await db.SaveChangesAsync();
        }

        w.Hidden.DisplayName = "Theodora Lindqvist";
        await GuestKit.ClimbAsync(w, w.Hidden, Yesterday, Yesterday);
        return w;
    }

    private static async Task ChangeAsync(VisitorContentWorld w, string change)
    {
        await using var db = w.Harness.CreateContext();
        var comment = await db.BoulderComments.SingleAsync();
        switch (change)
        {
            case "suspended":
                await db.Users.Where(u => u.Id == w.Hidden.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
                break;
            case "left the wall":
                await db.WallMembers.Where(m => m.UserId == w.Hidden.Id).ExecuteDeleteAsync();
                break;
            case "comment removed":
                await db.BoulderComments.ExecuteDeleteAsync();
                break;
            case "comment reported":
                db.Add(new ContentReport { WallId = w.Harness.WallId, ReporterId = w.Sharing.Id, TargetKind = ReportTargetKind.Comment, TargetId = comment.Id });
                break;
            case "another comment":
                db.Add(new BoulderComment { BoulderId = w.BoulderId, UserId = w.Hidden.Id, Text = "one more" });
                break;
        }

        await db.SaveChangesAsync();
    }

    private static ActivityLogEntry Entry(VisitorContentWorld w, ActivityType type, DateTimeOffset at) =>
        new() { WallId = w.Harness.WallId, UserId = w.Hidden.Id, Type = type, BoulderId = w.BoulderId, Timestamp = at, Details = "private-details" };
}
