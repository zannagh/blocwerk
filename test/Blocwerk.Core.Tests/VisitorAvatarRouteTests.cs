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
    public async Task TheAvatarRoute_ServesThisVisitsBlurToTheHidden_TheCleanedPictureOfTheSharing_AndRefusesEverythingElse()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var picture = ExifJpeg.Build(TestImages.Noise(600, 600));
        var hidden = await MemberAsync(h, "hidden@test", picture, shares: false);
        var alsoHidden = await MemberAsync(h, "also-hidden@test", picture, shares: false);
        var sharing = await MemberAsync(h, "sharing@test", picture, shares: true);
        var listed = await MemberAsync(h, "listed@test", picture, shares: true);
        ((TestRootDbContextFactory)h.RootContextFactory).HiddenAccountIds = [listed.Id];
        var (otherWallId, otherWallMember) = await OtherWallMemberAsync(h, picture);
        await SetPublicAsync(h, h.WallId, true);
        var site = new Site(h);
        var token = site.Keys.Issue(h.WallId);
        var visit = site.Keys.Open(token, h.WallId)!;
        string Handle(Guid user) => VisitorIdentities.HandleOf(visit, user);

        var blurred = await site.GetAsync(h.WallId, token, Handle(hidden.Id));
        var blurredAgain = await site.GetAsync(h.WallId, token, Handle(hidden.Id));
        var otherHidden = await site.GetAsync(h.WallId, token, Handle(alsoHidden.Id));
        var shown = await site.GetAsync(h.WallId, token, Handle(sharing.Id));
        var secondToken = site.Keys.Issue(h.WallId);
        var nextVisit = await site.GetAsync(h.WallId, secondToken, VisitorIdentities.HandleOf(site.Keys.Open(secondToken, h.WallId)!, hidden.Id));

        Assert.NotNull(blurred);
        Assert.Equal(blurred.Bytes, blurredAgain!.Bytes);
        Assert.NotEqual(blurred.Bytes, nextVisit!.Bytes);
        Assert.NotEqual(blurred.Bytes, otherHidden!.Bytes);
        Assert.Equal((blurred.ContentType, blurred.CacheControl), (otherHidden.ContentType, otherHidden.CacheControl));
        Assert.Equal((blurred.ContentType, blurred.CacheControl), (nextVisit.ContentType, nextVisit.CacheControl));
        Assert.True(blurred.Bytes.Length < 4000);
        Assert.NotNull(shown);
        Assert.NotEqual(picture, shown.Bytes);
        Assert.True(StoredPhotoSanitizer.IsCleanForPublic(shown.Bytes));
        Assert.True(shown.Bytes.Length > 20 * blurred.Bytes.Length, "the sharing person's picture is the real one, cleaned");
        Assert.Null(await site.GetAsync(h.WallId, token, hidden.Id.ToString("N")));
        Assert.Null(await site.GetAsync(h.WallId, token, hidden.Id.ToString()));
        Assert.Null(await site.GetAsync(h.WallId, secondToken, Handle(hidden.Id)));
        Assert.Null(await site.GetAsync(h.WallId, new string('a', 32), Handle(hidden.Id)));
        Assert.Null(await site.GetAsync(h.WallId, token, Handle(listed.Id)));
        Assert.Null(await site.GetAsync(h.WallId, token, Handle(otherWallMember)));
        Assert.Null(await site.GetAsync(h.WallId, token, Handle(Guid.NewGuid())));

        // The token of this wall opens nothing on another wall, public or not.
        await SetPublicAsync(h, otherWallId, true);
        Assert.Null(await site.GetAsync(otherWallId, token, Handle(otherWallMember)));
        Assert.Null(site.Keys.Open(token, otherWallId));

        // Consent withdrawn or the wall left: at once, though the visit's handles are still kept.
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == sharing.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoOnPublicWalls, false));
            await db.WallMembers.Where(m => m.WallId == h.WallId && m.UserId == alsoHidden.Id).ExecuteDeleteAsync();
        }

        Assert.True((await site.GetAsync(h.WallId, token, Handle(sharing.Id)))!.Bytes.Length < 4000);
        Assert.Null(await site.GetAsync(h.WallId, token, Handle(alsoHidden.Id)));

        site.Clock.Now += DataProtectedVisitKeys.Lifetime + TimeSpan.FromMinutes(1);
        Assert.Null(await site.GetAsync(h.WallId, token, Handle(hidden.Id)));
        site.Clock.Now -= DataProtectedVisitKeys.Lifetime + TimeSpan.FromMinutes(1);
        await SetPublicAsync(h, h.WallId, false);
        Assert.Null(await site.GetAsync(h.WallId, token, Handle(hidden.Id)));
    }

    [Fact]
    public async Task ThePeopleOfAWall_AreItsMembers_WithoutTheErasedSuspendedAndHidden()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var sharing = await MemberAsync(h, "sharing@test", [1], shares: true);
        var plain = await MemberAsync(h, "plain@test", null, shares: false);
        var erased = await MemberAsync(h, "erased@test", null, shares: true, u => u.DeletedAt = DateTimeOffset.UtcNow);
        var suspended = await MemberAsync(h, "suspended@test", null, shares: true, u => u.SuspendedAt = DateTimeOffset.UtcNow);
        var listed = await MemberAsync(h, "listed@test", null, shares: true);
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
        var member = await MemberAsync(h, "member@test", [1], shares: false);
        var clock = new VisitTestClock(DateTimeOffset.UtcNow);
        var handles = new VisitHandles(clock);
        var visit = VisitKey.New(h.WallId);
        await using var db = h.RootContextFactory.CreateDbContext();

        Assert.Equal(member.Id, await handles.FindAsync(db, visit, VisitorIdentities.HandleOf(visit, member.Id), default));
        var joined = await MemberAsync(h, "joined@test", [1], shares: false);
        Assert.Null(await handles.FindAsync(db, visit, VisitorIdentities.HandleOf(visit, joined.Id), default));
        clock.Now += VisitHandles.KeptFor + TimeSpan.FromSeconds(1);
        Assert.Equal(joined.Id, await handles.FindAsync(db, visit, VisitorIdentities.HandleOf(visit, joined.Id), default));
        Assert.Null(await handles.FindAsync(db, visit, "not-a-handle", default));
        for (var i = 0; i < VisitHandles.MaxVisits + 50; i++)
        {
            await handles.FindAsync(db, VisitKey.New(h.WallId), "x", default);
        }

        Assert.True(handles.Count <= VisitHandles.MaxVisits);
    }

    private static async Task<User> MemberAsync(
        WallTestHarness h, string identifier, byte[]? avatar, bool shares, Action<User>? configure = null)
    {
        var user = await h.AddMemberAsync(identifier, WallRole.Member);
        await using var db = h.CreateContext();
        var row = await db.Users.FirstAsync(u => u.Id == user.Id);
        (row.AvatarImage, row.AvatarContentType, row.SharesInfoOnPublicWalls) = (avatar, avatar is null ? null : "image/jpeg", shares);
        configure?.Invoke(row);
        await db.SaveChangesAsync();
        return user;
    }

    private static async Task<(Guid WallId, Guid UserId)> OtherWallMemberAsync(WallTestHarness h, byte[] avatar)
    {
        await using var db = h.CreateContext();
        var stranger = new User { Identifier = "elsewhere@test", DisplayName = "Elsewhere", AvatarImage = avatar, AvatarContentType = "image/jpeg" };
        var wall = new Wall { Name = "Elsewhere", OwnerId = stranger.Id };
        db.Users.Add(stranger);
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = stranger.Id, Role = WallRole.Admin });
        await db.SaveChangesAsync();
        return (wall.Id, stranger.Id);
    }

    private static async Task SetPublicAsync(WallTestHarness h, Guid wallId, bool isPublic)
    {
        await using var db = h.CreateContext();
        (await db.Walls.FirstAsync(w => w.Id == wallId)).IsPublic = isPublic;
        await db.SaveChangesAsync();
    }

    private sealed record Served(byte[] Bytes, string? ContentType, string CacheControl);

    private sealed class Site
    {
        private readonly ServiceProvider services;

        public Site(WallTestHarness h)
        {
            Keys = new DataProtectedVisitKeys(new EphemeralDataProtectionProvider(), Clock);
            services = new ServiceCollection()
                .AddSingleton(h.RootContextFactory)
                .AddSingleton(new PublicOnlyDbContextFactory(h.RootContextFactory))
                .AddSingleton<IVisitKeys>(Keys)
                .AddSingleton(new VisitHandles(Clock))
                .AddLogging()
                .BuildServiceProvider();
        }

        public VisitTestClock Clock { get; } = new(DateTimeOffset.UtcNow);

        public DataProtectedVisitKeys Keys { get; }

        public async Task<Served?> GetAsync(Guid wallId, string visit, string handle)
        {
            var http = new DefaultHttpContext { RequestServices = services };
            http.Response.Body = new MemoryStream();
            var result = await VisitorAvatarEndpoints.HandleAsync(wallId, visit, handle, http, default);
            Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
            if (result is NotFound)
            {
                return null;
            }

            await result.ExecuteAsync(http);
            return new Served(((MemoryStream)http.Response.Body).ToArray(), http.Response.ContentType, http.Response.Headers.CacheControl.ToString());
        }
    }
}
