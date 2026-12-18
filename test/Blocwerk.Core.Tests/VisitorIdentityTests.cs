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
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Who the people of a public wall are to one visit: by name only if they agreed, otherwise under a made-up name with a
/// blurred picture, and never by user id. Nothing makes a wall public in the product yet, so the tests flag one by hand.
/// </summary>
public sealed class VisitorIdentityTests
{
    [Fact]
    public void ThePool_HasHundredsOfDistinctNames_AndNoNumberedClimbers()
    {
        Assert.True(PseudonymPool.Names.Count >= 300, $"{PseudonymPool.Names.Count} names");
        Assert.Equal(PseudonymPool.Names.Count, PseudonymPool.Names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain(PseudonymPool.Names, n => n.Contains('#', StringComparison.Ordinal) || n.Any(char.IsDigit));
    }

    [Fact]
    public void APersonWhoShares_KeepsTheirName_EveryoneElse_GetsAPseudonymAndThePill_AndNoIdIsInTheAnswer()
    {
        var sharing = new VisitorPerson(Guid.NewGuid(), "Real Name", Shares: true, HasAvatar: true);
        var hidden = new VisitorPerson(Guid.NewGuid(), "Private Person", Shares: false, HasAvatar: true);
        var faceless = new VisitorPerson(Guid.NewGuid(), "No Picture", Shares: false, HasAvatar: false);

        var identities = VisitorIdentities.Assign(VisitKey.New(), [sharing, hidden, faceless]);
        var sent = JsonSerializer.Serialize(identities.Values);

        Assert.Equal(new VisitorIdentity("Real Name", false, identities[sharing.Id].AvatarHandle), identities[sharing.Id]);
        Assert.True(identities[hidden.Id].Hidden);
        Assert.Contains(identities[hidden.Id].Name, PseudonymPool.Names);
        Assert.NotNull(identities[hidden.Id].AvatarHandle);
        Assert.Null(identities[faceless.Id].AvatarHandle);
        Assert.DoesNotContain("Private Person", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("No Picture", sent, StringComparison.Ordinal);
        foreach (var person in new[] { sharing, hidden, faceless })
        {
            Assert.DoesNotContain(person.Id.ToString(), sent, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(person.Id.ToString("N"), sent, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void APseudonym_IsStableInsideAVisit_WhateverTheOrder_AndChangesWithTheNextVisit()
    {
        var people = Enumerable.Range(0, 25).Select(i => new VisitorPerson(Guid.NewGuid(), $"P{i}", false, true)).ToList();
        var visit = VisitKey.New();

        var first = VisitorIdentities.Assign(visit, people);
        var again = VisitorIdentities.Assign(visit, people.AsEnumerable().Reverse());
        var next = VisitorIdentities.Assign(VisitKey.New(), people);

        Assert.All(people, p => Assert.Equal(first[p.Id], again[p.Id]));
        Assert.True(people.Count(p => first[p.Id].Name != next[p.Id].Name) >= 20, "names change with the visit");
        Assert.All(people, p => Assert.NotEqual(first[p.Id].AvatarHandle, next[p.Id].AvatarHandle));
    }

    [Theory]
    [InlineData(200)]
    [InlineData(1500)]
    public void TwoPeople_NeverShareAName_EvenWhenThePoolRunsOut_AndNobodyGetsARealPersonsName(int count)
    {
        var taken = PseudonymPool.Names[0];
        var named = new VisitorPerson(Guid.NewGuid(), taken, Shares: true, HasAvatar: false);
        var people = Enumerable.Range(0, count).Select(i => new VisitorPerson(Guid.NewGuid(), $"P{i}", false, false)).Append(named).ToList();

        var identities = VisitorIdentities.Assign(VisitKey.New(), people);

        Assert.Equal(people.Count, identities.Values.Select(i => i.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Single(identities.Values, i => i.Name == taken);
        Assert.False(identities[named.Id].Hidden);
    }

    [Fact]
    public void AHandle_IsOpaque_AndAVisitKeyIsRandomHex()
    {
        var user = Guid.NewGuid();
        var visit = VisitKey.New();
        var handle = VisitorIdentities.HandleOf(visit, user);

        Assert.Matches("^[0-9a-f]{32}$", handle);
        Assert.Matches("^[0-9a-f]{32}$", visit.Value);
        Assert.NotEqual(user.ToString("N"), handle);
        Assert.NotEqual(handle, VisitorIdentities.HandleOf(VisitKey.New(), user));
        Assert.NotEqual(VisitKey.New(), VisitKey.New());
        Assert.Equal(visit, VisitKey.TryParse(visit.Value));
        Assert.Null(VisitKey.TryParse("nope"));
        Assert.Null(VisitKey.TryParse(visit.Value.ToUpperInvariant().Replace('0', 'G')));
    }

    [Fact]
    public void ABlurredAvatar_IsATinyNewImage_NotTheOriginal()
    {
        var original = ExifJpeg.Build(TestImages.Noise(800, 800));

        var blurred = BlurredAvatar.Make(original)!;
        using var decoded = SKBitmap.Decode(blurred);

        Assert.Equal((BlurredAvatar.Size, BlurredAvatar.Size), (decoded.Width, decoded.Height));
        Assert.True(blurred.Length < 4000, $"{blurred.Length} bytes");
        Assert.True(blurred.Length < original.Length / 20);
        Assert.NotEqual(ContentHash.ToHex(ContentHash.Of(original)), ContentHash.ToHex(ContentHash.Of(blurred)));
        Assert.Equal(blurred, BlurredAvatar.Make(original));
        Assert.False(StoredPhotoSanitizer.Inspect(blurred).HasLocation);
        Assert.DoesNotContain("Exif", System.Text.Encoding.Latin1.GetString(blurred), StringComparison.Ordinal);
        Assert.Null(BlurredAvatar.Make([1, 2, 3, 4]));
    }

    [Fact]
    public void TheLeaderboard_PutsScoresUnderTheVisitsIdentities_WithoutIds()
    {
        var sharing = new VisitorPerson(Guid.NewGuid(), "Real Name", true, false);
        var hidden = new VisitorPerson(Guid.NewGuid(), "Private Person", false, true);
        var gone = Guid.NewGuid();
        var identities = VisitorIdentities.Assign(VisitKey.New(), [sharing, hidden]);
        WallLeaderboardEntry[] board =
        [
            new(hidden.Id, "Private Person", true, "7a", 700, 950, 120),
            new(sharing.Id, "Real Name", false, "6b", 600, 800, 60),
            new(gone, "Left The Wall", false, "6a", 500, 100, 5),
        ];

        var rows = PublicLeaderboard.For(board, identities);
        var sent = JsonSerializer.Serialize(rows);

        Assert.Equal(new[] { 950, 800 }, rows.Select(r => r.Score).ToArray());
        Assert.True(rows[0].Hidden);
        Assert.Equal(identities[hidden.Id].Name, rows[0].Name);
        Assert.Equal(("Real Name", false), (rows[1].Name, rows[1].Hidden));
        Assert.DoesNotContain("Private Person", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("Left The Wall", sent, StringComparison.Ordinal);
        Assert.DoesNotContain(hidden.Id.ToString(), sent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("120", sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheAvatarRoute_ServesABlurToTheHidden_TheCleanedPictureOfTheSharing_AndRefusesEverythingElse()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var picture = ExifJpeg.Build(TestImages.Noise(600, 600));
        var hidden = await MemberAsync(h, "hidden@test", picture, shares: false);
        var sharing = await MemberAsync(h, "sharing@test", picture, shares: true);
        var listed = await MemberAsync(h, "listed@test", picture, shares: true);
        ((TestRootDbContextFactory)h.RootContextFactory).HiddenAccountIds = [listed.Id];
        var otherWall = await OtherWallMemberAsync(h, picture);
        await SetPublicAsync(h, h.WallId, true);
        var visit = VisitKey.New();
        string Handle(Guid user) => VisitorIdentities.HandleOf(visit, user);

        var blurred = await GetAsync(h, h.WallId, visit.Value, Handle(hidden.Id));
        var shown = await GetAsync(h, h.WallId, visit.Value, Handle(sharing.Id));

        Assert.Equal(BlurredAvatar.Make(picture), blurred);
        Assert.NotNull(shown);
        Assert.NotEqual(picture, shown);
        Assert.True(StoredPhotoSanitizer.IsCleanForPublic(shown));
        Assert.True(shown.Length > 20 * blurred!.Length, "the sharing person's picture is the real one, cleaned");
        Assert.Null(await GetAsync(h, h.WallId, visit.Value, hidden.Id.ToString("N")));
        Assert.Null(await GetAsync(h, h.WallId, visit.Value, hidden.Id.ToString()));
        Assert.Null(await GetAsync(h, h.WallId, VisitKey.New().Value, Handle(hidden.Id)));
        Assert.Null(await GetAsync(h, h.WallId, "not-a-visit", Handle(hidden.Id)));
        Assert.Null(await GetAsync(h, h.WallId, visit.Value, Handle(listed.Id)));
        Assert.Null(await GetAsync(h, h.WallId, visit.Value, Handle(otherWall)));
        Assert.Null(await GetAsync(h, h.WallId, visit.Value, Handle(Guid.NewGuid())));

        await SetPublicAsync(h, h.WallId, false);
        Assert.Null(await GetAsync(h, h.WallId, visit.Value, Handle(hidden.Id)));
        Assert.Null(await GetAsync(h, h.WallId, visit.Value, Handle(sharing.Id)));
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
    }

    private static async Task<byte[]?> GetAsync(WallTestHarness h, Guid wallId, string visit, string handle)
    {
        var services = new ServiceCollection()
            .AddSingleton(h.RootContextFactory)
            .AddSingleton(new PublicOnlyDbContextFactory(h.RootContextFactory))
            .AddLogging()
            .BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Response.Body = new MemoryStream();
        var result = await VisitorAvatarEndpoints.HandleAsync(wallId, visit, handle, http, default);
        Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
        if (result is NotFound)
        {
            return null;
        }

        await result.ExecuteAsync(http);
        return ((MemoryStream)http.Response.Body).ToArray();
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

    private static async Task<Guid> OtherWallMemberAsync(WallTestHarness h, byte[] avatar)
    {
        await using var db = h.CreateContext();
        var stranger = new User { Identifier = "elsewhere@test", DisplayName = "Elsewhere", AvatarImage = avatar, AvatarContentType = "image/jpeg" };
        var wall = new Wall { Name = "Elsewhere", OwnerId = stranger.Id };
        db.Users.Add(stranger);
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = stranger.Id, Role = WallRole.Admin });
        await db.SaveChangesAsync();
        return stranger.Id;
    }

    private static async Task SetPublicAsync(WallTestHarness h, Guid wallId, bool isPublic)
    {
        await using var db = h.CreateContext();
        (await db.Walls.FirstAsync(w => w.Id == wallId)).IsPublic = isPublic;
        await db.SaveChangesAsync();
    }
}
