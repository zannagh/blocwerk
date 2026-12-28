// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The boulder page as a demo for a guest of a public wall. A member who shares and one who does not both climbed,
/// commented, rated and posted a clip: the first is shown as they are, the second is nowhere, in the page or behind it.
/// </summary>
public sealed partial class GuestBoulderDemoTests
{
    // The controls a guest may use on the boulder page: they change the view of the wall, and none of them writes.
    private static readonly string[] ReadOnlyControls = ["class=\"bw-stage-open", "class=\"heat-tool boulder-focus-tool\"", "class=\"tb-btn tb-toggle\"", "class=\"visitor-pill-close\"", "data-visitor="];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGuestsBoulderPage_IsADemo_WithNobodyByNameWhoDoesNotShare(bool signedIn)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        var (clip, hiddenClip) = await EverybodyWasHereAsync(w, w.BoulderId);
        var user = VisitorContentWorld.Nobody();
        if (signedIn)
        {
            h.ActingUser = await w.VisitorBlockingAsync(w.Hidden);
            user = h.CurrentUser;
        }

        var (html, called) = await GuestPageRenderTests.RenderAsync<BoulderDetail>(w, user, GuestPageRenderTests.Route(w, w.BoulderId));
        var plain = ScopeAttribute().Replace(html, string.Empty);

        // Attempt, Send and Flash: look-alikes that carry no action, greyed out for somebody signed in, and the way in under them.
        Assert.Equal(3, AttemptButton().Matches(plain).Count);
        Assert.Equal(signedIn ? 3 : 0, Count(plain, $"disabled title=\"{GuestAttemptBar.MemberHint}\""));
        Assert.Equal(signedIn ? 0 : 3, Count(plain, "data-visitor=\"log\""));
        Assert.DoesNotContain("data-bw-action", html, StringComparison.Ordinal);
        Assert.Contains(
            signedIn
                ? $"<a href=\"/walls/{h.WallId}/request-access\">Request access</a> <span>to log your climbs</span>"
                : $"<a href=\"/account/login?returnUrl={Uri.EscapeDataString($"/walls/{h.WallId}/boulders/{w.BoulderId}")}\">Sign in</a> <span>to log your climbs</span>",
            plain,
            StringComparison.Ordinal);

        // Who shares is there: comment, clip and what they did.
        Assert.Contains("shared-comment", html, StringComparison.Ordinal);
        Assert.Contains($"/api/beta-videos/{clip}", html, StringComparison.Ordinal);
        Assert.Contains($"{w.Sharing.DisplayName} commented on this boulder", html, StringComparison.Ordinal);

        // Nobody else is by name, their older comment is not there, and nothing personal of anyone: no id, rating, vote, own marks, backdating or time of day.
        foreach (var secret in new[]
                 {
                     w.Hidden.DisplayName, w.Hidden.Id.ToString(), w.Sharing.Id.ToString(), h.Owner.Id.ToString(), "secret-comment",
                     hiddenClip.ToString(), "logged an attempt", "rating-summary", "rating-count", "Log at a specific time", "vote-said",
                     "/profile/", "/api/users/", "comment-time", "public-comment-skeleton", "delete-btn",
                 })
        {
            Assert.DoesNotContain(secret, html, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain("ph-row", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<form", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<textarea", html, StringComparison.OrdinalIgnoreCase);
        var enabled = Control().Matches(html).Select(m => m.Value)
            .Where(tag => !tag.Contains(" disabled", StringComparison.Ordinal) && !ReadOnlyControls.Any(c => tag.Contains(c, StringComparison.Ordinal)));
        Assert.Empty(enabled);
        Assert.All(called, c => Assert.True(c.StartsWith("IKioskContext.", StringComparison.Ordinal) || c.StartsWith("IJSRuntime.", StringComparison.Ordinal), c));
    }

    [Fact]
    public async Task AQuietBoulder_SaysSo_AndAnArchivedOneStaysRefused()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await EverybodyWasHereAsync(w, w.BoulderId);
        var quiet = await w.BoulderAsync(_ => { });
        var archived = await w.BoulderAsync(b => b.IsArchived = true);
        await EverybodyWasHereAsync(w, archived);
        var nobody = VisitorContentWorld.Nobody();

        var busy = (await GuestPageRenderTests.RenderAsync<BoulderDetail>(w, nobody, GuestPageRenderTests.Route(w, w.BoulderId))).Html;
        var empty = (await GuestPageRenderTests.RenderAsync<BoulderDetail>(w, nobody, GuestPageRenderTests.Route(w, quiet))).Html;
        var refused = (await GuestPageRenderTests.RenderAsync<BoulderDetail>(w, nobody, GuestPageRenderTests.Route(w, archived))).Html;

        Assert.DoesNotContain("No activity yet.", busy, StringComparison.Ordinal);
        Assert.Contains("No comments to show yet.", empty, StringComparison.Ordinal);
        Assert.Contains("No activity yet.", empty, StringComparison.Ordinal);
        Assert.Equal(0, Count(empty, "class=\"comment-row\""));
        Assert.Contains("This boulder isn't public.", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("shared-comment", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("ph-row", refused, StringComparison.Ordinal);
    }

    /// <summary>What a sharer left on a boulder, lost again by each thing that must hide it. Every case fails when its filter goes.</summary>
    [Theory]
    [InlineData("none", 1, 1, 2)]
    [InlineData("left the wall", 0, 0, 0)]
    [InlineData("suspended", 0, 0, 0)]
    [InlineData("stopped sharing", 0, 0, 0)]
    [InlineData("viewer blocks them", 0, 0, 0)]
    [InlineData("they block the viewer", 0, 0, 0)]
    [InlineData("boulder archived", 0, 0, 0)]
    [InlineData("boulder is a draft", 0, 0, 0)]
    [InlineData("boulder of another wall", 0, 0, 0)]
    [InlineData("clip not ready", 1, 0, 1)]
    [InlineData("comment deleted", 0, 1, 1)]
    public async Task WhatASharerLeft_IsGone_WithEachThingThatHidesIt(string change, int comments, int videos, int activity)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        await EverybodyWasHereAsync(w, w.BoulderId);
        var viewer = await w.VisitorBlockingAsync(w.Hidden);
        var wallId = h.WallId;
        var boulderId = w.BoulderId;
        await using (var db = h.CreateContext())
        {
            var sharer = db.Users.Where(u => u.Id == w.Sharing.Id);
            var boulder = db.Boulders.Where(b => b.Id == w.BoulderId);
            switch (change)
            {
                case "left the wall":
                    await db.WallMembers.Where(m => m.WallId == wallId && m.UserId == w.Sharing.Id).ExecuteDeleteAsync();
                    break;
                case "suspended":
                    await sharer.ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
                    break;
                case "stopped sharing":
                    await sharer.ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoOnPublicWalls, false));
                    break;
                case "viewer blocks them":
                    db.UserBlocks.Add(new UserBlock { BlockerId = viewer.Id, BlockedId = w.Sharing.Id });
                    break;
                case "they block the viewer":
                    db.UserBlocks.Add(new UserBlock { BlockerId = w.Sharing.Id, BlockedId = viewer.Id });
                    break;
                case "boulder archived":
                    await boulder.ExecuteUpdateAsync(s => s.SetProperty(b => b.IsArchived, true));
                    break;
                case "boulder is a draft":
                    await boulder.ExecuteUpdateAsync(s => s.SetProperty(b => b.IsDraft, true));
                    break;
                case "boulder of another wall":
                    boulderId = await ElsewhereAsync(w);
                    break;
                case "clip not ready":
                    await db.BetaVideos.ExecuteUpdateAsync(s => s.SetProperty(v => v.EncodingStatus, BetaVideoEncodingStatus.Pending));
                    break;
                case "comment deleted":
                    await db.BoulderComments.Where(c => c.UserId == w.Sharing.Id).ExecuteDeleteAsync();
                    break;
            }

            await db.SaveChangesAsync();
        }

        var content = await GuestKit.BoulderAsync(w, viewer.Id, boulderId);

        Assert.Equal((comments, videos, activity), (content.Comments.Count, content.Videos.Count, content.Activity.Count(a => !a.Person.MadeUp)));

        // What is carried is a name and the content: no id of a person or a comment, no time, no picture.
        var state = JsonSerializer.Serialize(content);
        Assert.DoesNotContain(w.Hidden.DisplayName, state, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret-comment", state, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Hidden.Id.ToString(), state, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(w.Sharing.Id.ToString(), state, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task OpeningABoulder_CostsOneRead_IsRefusedWhenTheAddressHasNoneLeft_AndReadsNothingOnceTheWallIsPrivate()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        await EverybodyWasHereAsync(w, w.BoulderId);
        var budget = Substitute.For<IGuestReadBudget>();
        budget.TryTake().Returns(true);
        var reader = new PublicGuestReader(
            new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On), h.RootContextFactory, VisitorContentWorld.Nobody(), Substitute.For<IKioskContext>(), budget);

        var shown = await reader.BoulderAsync(h.WallId, w.BoulderId);
        budget.TryTake().Returns(false);
        var refused = await reader.BoulderAsync(h.WallId, w.BoulderId);
        var limited = reader.Limited;
        var onceThenNone = Substitute.For<IGuestReadBudget>();
        onceThenNone.TryTake().Returns(true, false);
        var page = (await GuestPageRenderTests.RenderAsync<BoulderDetail>(w, VisitorContentWorld.Nobody(), GuestPageRenderTests.Route(w, w.BoulderId), budget: onceThenNone)).Html;
        budget.TryTake().Returns(true);
        await w.SetPublicAsync(false);
        budget.ClearReceivedCalls();
        var afterwards = await reader.BoulderAsync(h.WallId, w.BoulderId);

        Assert.Single(shown!.Comments);
        budget.DidNotReceive().TryTake();
        Assert.Null(refused);
        Assert.True(limited);
        Assert.Contains("Too many page loads from this address", page, StringComparison.Ordinal);
        Assert.DoesNotContain("shared-comment", page, StringComparison.Ordinal);

        // The grant is asked again on every boulder: a wall that went private has nothing, and costs nothing.
        Assert.Same(PublicGuestBoulder.None, afterwards);
    }

    // The sharer is a member of a second wall too, with a comment, a ready clip and an entry on a boulder there.
    private static async Task<Guid> ElsewhereAsync(VisitorContentWorld w)
    {
        await using var db = w.Harness.CreateContext();
        var other = new Wall { Name = "Elsewhere", OwnerId = w.Sharing.Id };
        var boulder = new Boulder { WallId = other.Id, Name = "There", CreatedByUserId = w.Sharing.Id };
        db.AddRange(
            other,
            new WallMember { WallId = other.Id, UserId = w.Sharing.Id, Role = WallRole.Admin },
            boulder,
            new BoulderComment { BoulderId = boulder.Id, UserId = w.Sharing.Id, Text = "elsewhere" },
            new BetaVideo
            {
                BoulderId = boulder.Id, UploadedByUserId = w.Sharing.Id, ContentType = "video/mp4", Data = [1], EncodingStatus = BetaVideoEncodingStatus.Ready,
                MetadataRemovedAt = DateTimeOffset.UtcNow,
            },
            new ActivityLogEntry { WallId = other.Id, UserId = w.Sharing.Id, Type = ActivityType.CommentAdded, BoulderId = boulder.Id });
        await db.SaveChangesAsync();
        return boulder.Id;
    }

    // Both members commented, posted a clip, climbed and rated; the log has an entry for each of it.
    private static async Task<(Guid Clip, Guid HiddenClip)> EverybodyWasHereAsync(VisitorContentWorld w, Guid boulderId)
    {
        var clip = await w.VideoAsync(w.Sharing, boulderId: boulderId);
        var hiddenClip = await w.VideoAsync(w.Hidden, boulderId: boulderId);
        await using var db = w.Harness.CreateContext();
        foreach (var (person, text) in new[] { (w.Sharing, "shared-comment"), (w.Hidden, "secret-comment") })
        {
            db.AddRange(
                new BoulderComment { BoulderId = boulderId, UserId = person.Id, Text = text },
                new Attempt { BoulderId = boulderId, UserId = person.Id, Type = AttemptType.Send },
                new BoulderRating { BoulderId = boulderId, UserId = person.Id, Stars = 4 },
                Entry(w, person, ActivityType.CommentAdded, boulderId),
                Entry(w, person, ActivityType.BetaVideoUploaded, boulderId),
                Entry(w, person, ActivityType.AttemptLogged, boulderId));
        }

        await db.SaveChangesAsync();
        return (clip, hiddenClip);
    }

    private static ActivityLogEntry Entry(VisitorContentWorld w, User by, ActivityType type, Guid boulder) =>
        new() { WallId = w.Harness.WallId, UserId = by.Id, Type = type, BoulderId = boulder };

    private static int Count(string html, string part) => html.Split(part).Length - 1;

    [GeneratedRegex(" b-[a-z0-9]+(=\"\")?")]
    private static partial Regex ScopeAttribute();

    [GeneratedRegex("<button type=\"button\" class=\"attempt-btn (try|send|flash)\" (disabled title=\"[^\"]+\"|aria-disabled=\"true\" data-visitor=\"log\")>")]
    private static partial Regex AttemptButton();

    [GeneratedRegex("<(button|input|select|textarea)\\b[^>]*>")]
    private static partial Regex Control();
}
