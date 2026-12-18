// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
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
using SkiaSharp;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The wall-scoped avatar route of a visit, the people it may show and the kept handle map. Nothing makes a wall public in
/// the product yet, so the tests flag one by hand.
/// </summary>
public sealed class VisitorAvatarRouteTests
{
    [Fact]
    public async Task TheAvatarRoute_ServesThisVisitsBlurToTheHidden_AndTheCleanedPictureToTheSharing()
    {
        using var s = await VisitorScene.CreateAsync();
        var secondToken = s.Site.Keys.Issue(s.WallId);

        var blurred = await s.GetAsync(s.Hidden.Id);
        var blurredAgain = await s.GetAsync(s.Hidden.Id);
        var otherHidden = await s.GetAsync(s.AlsoHidden.Id);
        var shown = await s.GetAsync(s.Sharing.Id);
        var nextVisit = await s.Site.GetAsync(
            s.WallId, secondToken, VisitorIdentities.HandleOf(s.Site.Keys.Open(secondToken, s.WallId)!, s.Hidden.Id));

        Assert.NotNull(blurred);
        Assert.Equal(blurred.Bytes, blurredAgain!.Bytes);
        Assert.NotEqual(blurred.Bytes, nextVisit!.Bytes);
        Assert.NotEqual(blurred.Bytes, otherHidden!.Bytes);
        Assert.Equal((blurred.ContentType, blurred.CacheControl), (otherHidden.ContentType, otherHidden.CacheControl));
        Assert.Equal((blurred.ContentType, blurred.CacheControl), (nextVisit.ContentType, nextVisit.CacheControl));
        Assert.True(blurred.Bytes.Length < 4000);
        Assert.NotNull(shown);
        Assert.NotEqual(s.Picture, shown.Bytes);
        Assert.True(StoredPhotoSanitizer.IsCleanForPublic(shown.Bytes));
        Assert.True(shown.Bytes.Length > 20 * blurred.Bytes.Length, "the sharing person's picture is the real one, cleaned");
    }

    [Fact]
    public async Task TheAvatarRoute_RefusesAUserId_AnotherVisit_AHiddenListAccount_AndAnotherWall()
    {
        using var s = await VisitorScene.CreateAsync();
        var secondToken = s.Site.Keys.Issue(s.WallId);

        Assert.NotNull(await s.GetAsync(s.Hidden.Id));
        Assert.Null(await s.Site.GetAsync(s.WallId, s.Token, s.Hidden.Id.ToString("N")));
        Assert.Null(await s.Site.GetAsync(s.WallId, s.Token, s.Hidden.Id.ToString()));
        Assert.Null(await s.Site.GetAsync(s.WallId, secondToken, s.Handle(s.Hidden.Id)));
        Assert.Null(await s.Site.GetAsync(s.WallId, new string('a', 32), s.Handle(s.Hidden.Id)));
        Assert.Null(await s.GetAsync(s.Listed.Id));
        Assert.Null(await s.GetAsync(s.OtherWallMember));
        Assert.Null(await s.GetAsync(Guid.NewGuid()));

        // The token of this wall opens nothing on another wall, public or not.
        await s.SetPublicAsync(s.OtherWallId, true);
        Assert.Null(await s.Site.GetAsync(s.OtherWallId, s.Token, s.Handle(s.OtherWallMember)));
        Assert.Null(s.Site.Keys.Open(s.Token, s.OtherWallId));
    }

    [Fact]
    public async Task AWithdrawnConsent_ALeftWall_AnExpiredVisit_AndAPrivateWall_CountAtOnce()
    {
        using var s = await VisitorScene.CreateAsync();
        Assert.True((await s.GetAsync(s.Sharing.Id))!.Bytes.Length > 4000);
        Assert.NotNull(await s.GetAsync(s.AlsoHidden.Id));
        await using (var db = s.Harness.CreateContext())
        {
            await db.Users.Where(u => u.Id == s.Sharing.Id).ExecuteUpdateAsync(x => x.SetProperty(u => u.SharesInfoOnPublicWalls, false));
            await db.WallMembers.Where(m => m.WallId == s.WallId && m.UserId == s.AlsoHidden.Id).ExecuteDeleteAsync();
        }

        // The visit's handles are still kept; the person is read again before anything is served.
        Assert.True((await s.GetAsync(s.Sharing.Id))!.Bytes.Length < 4000);
        Assert.Null(await s.GetAsync(s.AlsoHidden.Id));

        s.Site.Clock.Now += DataProtectedVisitKeys.Lifetime + TimeSpan.FromMinutes(1);
        Assert.Null(await s.GetAsync(s.Hidden.Id));
        s.Site.Clock.Now -= DataProtectedVisitKeys.Lifetime + TimeSpan.FromMinutes(1);
        await s.SetPublicAsync(s.WallId, false);
        Assert.Null(await s.GetAsync(s.Hidden.Id));
    }

    [Fact]
    public async Task APagesFirstBurstOfPictures_BuildsTheVisitsHandleMapOnce()
    {
        using var s = await VisitorScene.CreateAsync();
        var visit = VisitKey.New(s.WallId);

        var found = await Task.WhenAll(Enumerable.Range(0, 24).Select(_ => s.Site.Handles.FindAsync(visit, VisitorIdentities.HandleOf(visit, s.Hidden.Id))));

        Assert.All(found, f => Assert.Equal(s.Hidden.Id, f));
        Assert.Equal(1, s.Site.Handles.Builds);
    }

    [Fact]
    public async Task ThePeopleOfAWall_AreItsMembers_WithoutTheErasedSuspendedAndHidden()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var sharing = await VisitorScene.MemberAsync(h, "sharing@test", [1], shares: true);
        var plain = await VisitorScene.MemberAsync(h, "plain@test", null, shares: false);
        var erased = await VisitorScene.MemberAsync(h, "erased@test", null, shares: true, u => u.DeletedAt = DateTimeOffset.UtcNow);
        var suspended = await VisitorScene.MemberAsync(h, "suspended@test", null, shares: true, u => u.SuspendedAt = DateTimeOffset.UtcNow);
        var listed = await VisitorScene.MemberAsync(h, "listed@test", null, shares: true);
        ((TestRootDbContextFactory)h.RootContextFactory).HiddenAccountIds = [listed.Id];
        await using var db = h.RootContextFactory.CreateDbContext();

        var people = (await PublicPeople.OfWallAsync(db, h.WallId, default)).ToDictionary(p => p.Id);

        Assert.Equal(new[] { h.Owner.Id, sharing.Id, plain.Id }.Order(), people.Keys.Order());
        Assert.True(people[sharing.Id].Shares && people[sharing.Id].HasAvatar);
        Assert.False(people[plain.Id].Shares || people[plain.Id].HasAvatar);
        Assert.DoesNotContain(erased.Id, people.Keys);
        Assert.DoesNotContain(suspended.Id, people.Keys);
        Assert.Null(await PublicPeople.OneAsync(db, h.WallId, erased.Id, default));
        Assert.Equal(people[sharing.Id], await PublicPeople.OneAsync(db, h.WallId, sharing.Id, default));
    }

    [Fact]
    public async Task TheKeptHandles_AreBounded_AndReadTheMembersOncePerVisit()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var member = await VisitorScene.MemberAsync(h, "member@test", [1], shares: false);
        var clock = new VisitTestClock(DateTimeOffset.UtcNow);
        var handles = new VisitHandles(h.RootContextFactory, clock);
        var visit = VisitKey.New(h.WallId);

        Assert.Equal(member.Id, await handles.FindAsync(visit, VisitorIdentities.HandleOf(visit, member.Id)));
        var joined = await VisitorScene.MemberAsync(h, "joined@test", [1], shares: false);
        Assert.Null(await handles.FindAsync(visit, VisitorIdentities.HandleOf(visit, joined.Id)));
        Assert.Equal(1, handles.Builds);
        clock.Now += VisitHandles.KeptFor + TimeSpan.FromSeconds(1);
        Assert.Equal(joined.Id, await handles.FindAsync(visit, VisitorIdentities.HandleOf(visit, joined.Id)));
        Assert.Null(await handles.FindAsync(visit, "not-a-handle"));
        for (var i = 0; i < VisitHandles.MaxVisits + 50; i++)
        {
            await handles.FindAsync(VisitKey.New(h.WallId), "x");
        }

        Assert.True(handles.Count <= VisitHandles.MaxVisits);
    }
}
