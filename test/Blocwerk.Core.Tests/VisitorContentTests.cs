// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text;
using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Access;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// What a visit to a public wall is shown of comments and beta videos: a comment of someone who does not share their
/// info is a skeleton with no trace of its text, a video of theirs is not there at all, and no time of anybody's tick
/// is in any answer. Nothing makes a wall public in the product yet, so the tests flag one by hand.
/// </summary>
public sealed class VisitorContentTests
{
    private const string HiddenText = "Meet me at the wall on Thursday, I always climb at 7";

    [Fact]
    public async Task ACommentOfSomeoneWhoShares_IsWhole_AnyOther_IsASkeletonWithNoTraceOfItsText()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await w.CommentAsync(w.Sharing, "Nice crimp line");
        await w.CommentAsync(w.Hidden, HiddenText);
        var json = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId))!;
        var comments = JsonDocument.Parse(json).RootElement.EnumerateArray().ToList();

        Assert.Equal(2, comments.Count);
        Assert.Equal("Nice crimp line", comments[0].GetProperty("text").GetString());
        Assert.Equal(w.Sharing.DisplayName, comments[0].GetProperty("author").GetProperty("name").GetString());
        Assert.True(comments[0].TryGetProperty("id", out _) && comments[0].TryGetProperty("at", out _));
        Assert.False(comments[0].TryGetProperty("skeleton", out _));
        var skeleton = comments[1];
        Assert.Equal(new[] { "author", "skeleton" }, skeleton.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.True(skeleton.GetProperty("author").GetProperty("hidden").GetBoolean());
        var pseudonym = skeleton.GetProperty("author").GetProperty("name").GetString()!;
        Assert.Contains(PseudonymPool.Names, n => pseudonym.EndsWith(" " + n, StringComparison.Ordinal));
        Assert.DoesNotContain("Thursday", json, StringComparison.Ordinal);

        // The only number in a skeleton is its width, one of three: the text's length (52 here) is nowhere in it.
        Assert.Equal(2, skeleton.GetProperty("skeleton").GetInt32());
        Assert.Equal(52, HiddenText.Length);
        Assert.DoesNotContain(skeleton.EnumerateObject(), p => p.Value.ValueKind == JsonValueKind.Number && p.Value.GetInt32() == HiddenText.Length);
        foreach (var person in new[] { w.Sharing, w.Hidden, w.Harness.Owner })
        {
            Assert.DoesNotContain(person.Id.ToString(), json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(person.Id.ToString("N"), json, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(w.Hidden.DisplayName, json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWholeComment_NamesNobodyWhoDoesNotShare_ByAnyNameOfTheirs()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using (var db = w.Harness.CreateContext())
        {
            await db.Users.Where(u => u.Id == w.Hidden.Id).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.DisplayName, "Theodora Lindqvist").SetProperty(u => u.CustomDisplayName, "Crimpy Lind")
                .SetProperty(u => u.LoginUsername, "tlq77").SetProperty(u => u.Identifier, "local__0123456789"));
        }

        await w.CommentAsync(w.Sharing, "Theodora Lindqvist, Crimpy, tlq77 or @tlq77 at the local wall, 0170 123 45 67");

        var json = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId))!;

        Assert.Equal(
            "someone, someone, someone or someone at the local wall, [removed]",
            JsonDocument.Parse(json).RootElement[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task ReportedCommentsAndClips_AreLeftOut_UntilTheReportIsDecided()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await w.CommentAsync(w.Sharing, "whole");
        await w.CommentAsync(w.Hidden, "skeleton");
        var clip = await w.VideoAsync(w.Sharing);
        await using (var db = w.Harness.CreateContext())
        {
            foreach (var comment in await db.BoulderComments.Select(c => c.Id).ToListAsync())
            {
                db.Add(Report(ReportTargetKind.Comment, comment));
            }

            db.Add(Report(ReportTargetKind.BetaVideo, clip));
            await db.SaveChangesAsync();
        }

        Assert.Equal((0, 0), (await CountAsync(VisitorContentEndpoints.CommentsAsync), await CountAsync(VisitorContentEndpoints.VideosAsync)));
        await using (var db = w.Harness.CreateContext())
        {
            await db.ContentReports.ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReportStatus.Dismissed));
        }

        Assert.Equal((2, 1), (await CountAsync(VisitorContentEndpoints.CommentsAsync), await CountAsync(VisitorContentEndpoints.VideosAsync)));

        ContentReport Report(ReportTargetKind kind, Guid target) =>
            new() { WallId = w.Harness.WallId, ReporterId = w.Hidden.Id, TargetUserId = w.Sharing.Id, TargetKind = kind, TargetId = target };

        async Task<int> CountAsync(Func<Guid, string, Guid, HttpContext, CancellationToken, Task<IResult>> route) =>
            JsonDocument.Parse((await w.GetAsync(route, w.NewVisit(), w.BoulderId))!).RootElement.GetArrayLength();
    }

    [Fact]
    public async Task ASkeleton_TellsOnlyOneOfThreeWidths_TheSameForTextsOfDifferentLengthInABucket()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        foreach (var length in new[] { 1, 40, 41, 140, 141, 900 })
        {
            await w.CommentAsync(w.Hidden, new string('x', length));
        }

        var json = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId))!;
        var skeletons = JsonDocument.Parse(json).RootElement.EnumerateArray().ToList();

        Assert.Equal(new[] { 1, 1, 2, 2, 3, 3 }, skeletons.Select(s => s.GetProperty("skeleton").GetInt32()).ToArray());
        Assert.Equal(skeletons[0].GetRawText(), skeletons[1].GetRawText());
        Assert.Equal(skeletons[2].GetRawText(), skeletons[3].GetRawText());
        Assert.Equal(skeletons[4].GetRawText(), skeletons[5].GetRawText());
        Assert.DoesNotContain("xx", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheRoutes_RefuseAPrivateWall_ADraft_AnArchivedBoulder_AnotherWallsBoulder_AndABadVisit()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await w.CommentAsync(w.Sharing, "hello");
        var visit = w.NewVisit();
        var draft = await w.BoulderAsync(b => b.IsDraft = true);
        var archived = await w.BoulderAsync(b => b.IsArchived = true);

        Assert.NotNull(await w.GetAsync(VisitorContentEndpoints.CommentsAsync, visit, w.BoulderId));
        Assert.Null(await w.GetAsync(VisitorContentEndpoints.CommentsAsync, visit, draft));
        Assert.Null(await w.GetAsync(VisitorContentEndpoints.VideosAsync, visit, archived));
        Assert.Null(await w.GetAsync(VisitorContentEndpoints.CommentsAsync, "nope", w.BoulderId));
        Assert.Null(await w.GetAsync(VisitorContentEndpoints.CommentsAsync, visit, w.BoulderId, wallId: Guid.NewGuid()));

        await w.SetPublicAsync(false);
        Assert.Null(await w.GetAsync(VisitorContentEndpoints.CommentsAsync, visit, w.BoulderId));
        Assert.Null(await w.GetAsync(VisitorContentEndpoints.VideosAsync, visit, w.BoulderId));
    }

    [Fact]
    public async Task OnlyVideosOfPeopleWhoShare_AreListed_AndTheOthersAreNotEvenCounted()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var shown = await w.VideoAsync(w.Sharing);
        var hidden = await w.VideoAsync(w.Hidden);
        var pending = await w.VideoAsync(w.Sharing, BetaVideoEncodingStatus.Pending);

        var json = (await w.GetAsync(VisitorContentEndpoints.VideosAsync, w.NewVisit(), w.BoulderId))!;
        var videos = JsonDocument.Parse(json).RootElement.EnumerateArray().ToList();

        var only = Assert.Single(videos);
        Assert.Equal(shown, only.GetProperty("id").GetGuid());
        Assert.Equal(w.Sharing.DisplayName, only.GetProperty("author").GetProperty("name").GetString());
        Assert.DoesNotContain(hidden.ToString(), json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(pending.ToString(), json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(w.Hidden.Id.ToString(), json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AVisitor_MayWatchAVideo_OnlyWhileItsUploaderShares_OnAVisibleBoulderOfAPublicWall()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var shown = await w.VideoAsync(w.Sharing);
        var hidden = await w.VideoAsync(w.Hidden);
        var onDraft = await w.VideoAsync(w.Sharing, boulderId: await w.BoulderAsync(b => b.IsDraft = true));
        var videos = w.VideosForNobody();

        Assert.NotNull(await videos.GetVideoFileAsync(shown));
        Assert.NotNull(await videos.GetThumbnailAsync(shown));
        Assert.NotNull(await videos.GetVideoFileAsync(shown, "junk-token"));
        foreach (var id in new[] { hidden, onDraft, Guid.NewGuid() })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => videos.GetVideoFileAsync(id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => videos.GetThumbnailAsync(id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => videos.GetHlsDirectoryAsync(id));
            Assert.Null(await videos.GetVideoFileAsync(id, "junk-token"));
            Assert.Null(await videos.GetThumbnailAsync(id, "junk-token"));
        }

        // Consent withdrawn, and the wall private again: both take the clip away at once.
        await w.SetSharingAsync(w.Sharing.Id, false);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => videos.GetVideoFileAsync(shown));
        await w.SetSharingAsync(w.Sharing.Id, true);
        Assert.NotNull(await videos.GetVideoFileAsync(shown));
        await w.SetPublicAsync(false);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => videos.GetVideoFileAsync(shown));
        Assert.Null(await videos.GetThumbnailAsync(shown, "junk-token"));
    }

    [Fact]
    public async Task AMember_AndAServiceWithoutPublicAccess_ReadVideosAsBefore()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var hidden = await w.VideoAsync(w.Hidden);

        Assert.NotNull(await w.Harness.BetaVideoService.GetVideoFileAsync(hidden));
        Assert.NotNull(await w.VideosFor(w.Harness.Owner).GetVideoFileAsync(hidden));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new BetaVideoService(
            w.Harness.DbContextFactory, VisitorContentWorld.Nobody(), w.Harness.ActivityLog, w.Harness.BetaStorage,
            NullLogger<BetaVideoService>.Instance).GetVideoFileAsync(hidden));
    }

    [Fact]
    public async Task ABlock_NeverRemovesASkeleton_SoItCannotUnmaskAHiddenMember()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await w.CommentAsync(w.Hidden, HiddenText);
        await w.CommentAsync(w.Sharing, "visible to all");
        await w.CommentAsync(w.Hidden, "second one");
        var blocker = await w.VisitorBlockingAsync(w.Hidden);
        var visit = w.NewVisit();

        var asNobody = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, visit, w.BoulderId))!;
        var asTheBlocker = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, visit, w.BoulderId, viewer: blocker))!;

        Assert.Equal(asNobody, asTheBlocker);
        Assert.Equal(2, JsonDocument.Parse(asTheBlocker).RootElement.EnumerateArray().Count(c => c.TryGetProperty("skeleton", out _)));
    }

    [Fact]
    public async Task ABlock_WithholdsANamedPersonsCommentsAndVideos_FromTheBlockerOnly()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await w.CommentAsync(w.Sharing, "from someone I blocked");
        await w.CommentAsync(w.Hidden, HiddenText);
        var clip = await w.VideoAsync(w.Sharing);
        var blocker = await w.VisitorBlockingAsync(w.Sharing);
        var visit = w.NewVisit();

        var asNobody = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, visit, w.BoulderId))!;
        var asTheBlocker = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, visit, w.BoulderId, viewer: blocker))!;
        var videosAsNobody = (await w.GetAsync(VisitorContentEndpoints.VideosAsync, visit, w.BoulderId))!;
        var videosAsTheBlocker = (await w.GetAsync(VisitorContentEndpoints.VideosAsync, visit, w.BoulderId, viewer: blocker))!;

        Assert.Contains("from someone I blocked", asNobody, StringComparison.Ordinal);
        Assert.DoesNotContain("from someone I blocked", asTheBlocker, StringComparison.Ordinal);
        Assert.Single(JsonDocument.Parse(asTheBlocker).RootElement.EnumerateArray(), c => c.TryGetProperty("skeleton", out _));
        Assert.Contains(clip.ToString(), videosAsNobody, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("[]", videosAsTheBlocker);
    }

    [Fact]
    public async Task AVisitor_GetsNoClip_OfSomeoneWhoLeftTheWall_OrOneThatIsNotReady()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var failed = await w.VideoAsync(w.Sharing, BetaVideoEncodingStatus.Failed);
        var pending = await w.VideoAsync(w.Sharing, BetaVideoEncodingStatus.Pending);
        var ready = await w.VideoAsync(w.Sharing);
        var videos = w.VideosForNobody();

        Assert.NotNull(await videos.GetVideoFileAsync(ready));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => videos.GetVideoFileAsync(failed));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => videos.GetThumbnailAsync(pending));
        var listed = (await w.GetAsync(VisitorContentEndpoints.VideosAsync, w.NewVisit(), w.BoulderId))!;
        Assert.DoesNotContain(failed.ToString(), listed, StringComparison.OrdinalIgnoreCase);

        await using (var db = w.Harness.CreateContext())
        {
            await db.WallMembers.Where(m => m.WallId == w.Harness.WallId && m.UserId == w.Sharing.Id).ExecuteDeleteAsync();
        }

        // Still sharing, no longer a member: the saved id opens nothing.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => videos.GetVideoFileAsync(ready));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => videos.GetThumbnailAsync(ready));
    }

    [Fact]
    public async Task AVisitorsClipAndPoster_AreNoStore_AMembersAreAsBefore_AndAVisitorGetsNoHls()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var clip = await w.VideoAsync(w.Sharing);
        var visitorFile = new DefaultHttpContext();
        var visitorPoster = new DefaultHttpContext();
        var memberFile = new DefaultHttpContext();
        var memberPoster = new DefaultHttpContext();

        await BetaVideoFileEndpoints.ServeVideoAsync(clip, null, visitorFile, w.VideosForNobody());
        await BetaVideoFileEndpoints.ServeThumbnailAsync(clip, "junk-token", visitorPoster, w.VideosForNobody());
        await BetaVideoFileEndpoints.ServeVideoAsync(clip, null, memberFile, w.VideosFor(w.Harness.Owner));
        await BetaVideoFileEndpoints.ServeThumbnailAsync(clip, null, memberPoster, w.VideosFor(w.Harness.Owner));

        Assert.Equal("no-store", visitorFile.Response.Headers.CacheControl.ToString());
        Assert.Equal("no-store", visitorPoster.Response.Headers.CacheControl.ToString());
        Assert.Equal(string.Empty, memberFile.Response.Headers.CacheControl.ToString());
        Assert.Equal(string.Empty, memberPoster.Response.Headers.CacheControl.ToString());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => w.VideosForNobody().GetHlsDirectoryAsync(clip));
        Assert.Null(await w.VideosForNobody().GetHlsDirectoryAsync(clip, "junk-token"));
    }

    [Fact]
    public async Task AMembersRead_NeverAsksTheVisitorPath()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var clip = await w.VideoAsync(w.Hidden);
        var member = Substitute.For<ICurrentUserService>();
        member.GetCurrentUserAsync().Returns(w.Harness.Owner);

        // A visitor check that cannot run: its contexts throw. A member's read must not touch it.
        var unusable = new PublicVideoAccess(new ThrowingRootDbContextFactory(), new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, Blocwerk.Core.Access.PublicWallsSwitch.On));
        var videos = new BetaVideoService(
            w.Harness.DbContextFactory, member, w.Harness.ActivityLog, w.Harness.BetaStorage, NullLogger<BetaVideoService>.Instance,
            publicAccess: unusable);

        Assert.NotNull(await videos.GetVideoFileAsync(clip));
        Assert.NotNull(await videos.GetThumbnailAsync(clip));
        await Assert.ThrowsAsync<InvalidOperationException>(() => unusable.MayWatchAsync(clip));
    }
}
