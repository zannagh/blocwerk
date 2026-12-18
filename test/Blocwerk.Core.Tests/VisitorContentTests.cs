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
    public async Task ASignedInVisitorsBlocks_Apply_ToWhatTheySeeOfPeopleWhoShare()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await w.CommentAsync(w.Sharing, "from someone I blocked");
        var visitor = await MeProfileControllerTests.AddUserAsync(w.Harness, "visitor@test");
        await using (var db = w.Harness.CreateContext())
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = visitor.Id, BlockedId = w.Sharing.Id });
            await db.SaveChangesAsync();
        }

        var asNobody = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId))!;
        var asTheBlocker = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId, viewer: visitor))!;

        Assert.Contains("from someone I blocked", asNobody, StringComparison.Ordinal);
        Assert.DoesNotContain("from someone I blocked", asTheBlocker, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryFieldAVisitIsSent_IsDecided_AndNoneIsATimeOfATickOrAUserId()
    {
        // Type.Property -> what it is. A field added to one of these records fails here until someone decides it.
        var decided = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["VisitorIdentity.Name"] = "the name by consent, else the visit's pseudonym",
            ["VisitorIdentity.Hidden"] = "the pill",
            ["VisitorIdentity.AvatarHandle"] = "opaque per visit",
            ["PublicComment.Author"] = "identity",
            ["PublicComment.Id"] = "whole comments only",
            ["PublicComment.Text"] = "whole comments only",
            ["PublicComment.At"] = "whole comments only: the time of a comment someone shares, never of a tick",
            ["PublicComment.Skeleton"] = "one of three widths",
            ["PublicVideo.Id"] = "clips of people who share only",
            ["PublicVideo.Author"] = "identity",
            ["PublicVideo.HasThumbnail"] = "flag",
            ["PublicVideo.HasHls"] = "flag",
            ["PublicLeaderboardEntry.Name"] = "identity",
            ["PublicLeaderboardEntry.Hidden"] = "the pill",
            ["PublicLeaderboardEntry.AvatarHandle"] = "opaque per visit",
            ["PublicLeaderboardEntry.HardestSendGrade"] = "aggregate",
            ["PublicLeaderboardEntry.HardestSendScore"] = "aggregate",
            ["PublicLeaderboardEntry.Score"] = "aggregate",
        };
        var types = new[] { typeof(VisitorIdentity), typeof(PublicComment), typeof(PublicVideo), typeof(PublicLeaderboardEntry) };
        var fields = types.SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => (Key: $"{t.Name}.{p.Name}", p.PropertyType)))
            .Where(f => f.Key.Split('.')[1] != "EqualityContract")
            .ToList();

        Assert.Equal(decided.Keys.Order(), fields.Select(f => f.Key).Order());
        Assert.Equal(
            ["PublicComment.At"],
            fields.Where(f => f.PropertyType == typeof(DateTimeOffset) || f.PropertyType == typeof(DateTimeOffset?) || f.PropertyType == typeof(DateTime)).Select(f => f.Key));
        Assert.DoesNotContain(fields, f => f.Key.Contains("UserId", StringComparison.Ordinal));
        Assert.Equal(["PublicComment.Id", "PublicVideo.Id"], fields.Where(f => f.PropertyType == typeof(Guid) || f.PropertyType == typeof(Guid?)).Select(f => f.Key).Order());
    }
}
