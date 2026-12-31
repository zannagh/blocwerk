// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text;
using System.Text.Json;
using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Web.Endpoints;
using Blocwerk.Web.Endpoints.Feed;
using NSubstitute;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The feed of a public wall for a reader with no other grant: an allow-list of kinds, delivered as signals with no
/// person in them, and never a row of a private wall. Nothing makes a wall public in the product yet, so each test flags
/// one by hand.
/// </summary>
public sealed class PublicFeedTests
{
    [Fact]
    public void EveryFeedKind_IsListedForThePublic_OrWithheld()
    {
        var kinds = typeof(FeedKinds).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();
        Assert.True(kinds.Count >= 30, "the scan found the kinds");

        var undecided = kinds.Where(k => !PublicFeedKinds.Listed.Contains(k) && !PublicFeedKinds.Withheld.Contains(k)).ToList();
        var both = PublicFeedKinds.Listed.Intersect(PublicFeedKinds.Withheld).ToList();
        var unknown = PublicFeedKinds.Listed.Concat(PublicFeedKinds.Withheld).Except(kinds).ToList();

        Assert.True(undecided.Count == 0, $"decide for the public feed: {string.Join(", ", undecided)}");
        Assert.Empty(both);
        Assert.Empty(unknown);
    }

    [Theory]
    [InlineData(FeedKinds.UserProfile)]
    [InlineData(FeedKinds.CommentAdded)]
    [InlineData(FeedKinds.CommentDeleted)]
    [InlineData(FeedKinds.ActivityAdded)]
    [InlineData(FeedKinds.MemberChanged)]
    [InlineData(FeedKinds.VideoAdded)]
    [InlineData(FeedKinds.GalleryChanged)]
    [InlineData(FeedKinds.BoulderStats)]
    [InlineData("something.new")]
    public void APublicViewer_IsNeverAllowedAPeopleKind_OrAnUnknownOne(string kind)
    {
        var row = new WallChange { WallId = Guid.NewGuid(), Kind = kind, Audience = FeedAudience.Wall };

        Assert.False(FeedViewer.Public().Allows(row));
        Assert.True(FeedViewer.Anonymous().Allows(row));
    }

    [Fact]
    public void APublicViewer_ReadsWallRowsOnly_AndCarriesNoUser()
    {
        var viewer = FeedViewer.Public();
        var wallRow = new WallChange { WallId = Guid.NewGuid(), Kind = FeedKinds.BoulderChanged, Audience = FeedAudience.Wall };
        var membersRow = new WallChange { WallId = wallRow.WallId, Kind = FeedKinds.BoulderChanged, Audience = FeedAudience.Members };
        var ownRow = new WallChange
        {
            WallId = wallRow.WallId, Kind = FeedKinds.BoulderChanged, Audience = FeedAudience.User, AudienceUserId = Guid.NewGuid(),
        };

        Assert.True(viewer.Allows(wallRow));
        Assert.False(viewer.Allows(membersRow));
        Assert.False(viewer.Allows(ownRow));
        Assert.Null(viewer.UserId);
        Assert.Empty(viewer.MemberKinds);
    }

    [Fact]
    public async Task AnAnonymousReader_OfAPublicWall_GetsTheListedKinds_AsSignalsWithNoPerson()
    {
        await using var f = await PublicFixtureAsync();
        f.Caller = null;
        var owner = f.Harness.Owner;
        var changed = f.Row(FeedKinds.BoulderChanged, actor: owner.Id);
        changed.DataJson = $"{{\"name\":\"{owner.DisplayName}\",\"userId\":\"{owner.Id}\"}}";
        await f.CommitAsync(
            false,
            changed,
            f.Row(FeedKinds.CommentAdded, actor: owner.Id),
            f.Row(FeedKinds.UserProfile, actor: owner.Id, entityId: owner.Id),
            f.Row(FeedKinds.ActivityAdded, FeedAudience.Members, actor: owner.Id),
            f.Row(FeedKinds.HoldChanged, FeedAudience.Setters),
            f.Row(FeedKinds.TickMine, FeedAudience.User, owner.Id),
            f.Row(FeedKinds.HoldChanged, wallId: f.OtherWallId));

        var http = await f.WallChangesAsync($"?after={Uri.EscapeDataString(await f.BeginningAsync())}");
        var changes = FeedRouteFixture.Changes(http);
        var text = Encoding.UTF8.GetString(((MemoryStream)http.Response.Body).ToArray());

        Assert.Equal(StatusCodes.Status200OK, http.Response.StatusCode);
        var only = Assert.Single(changes.Events);
        Assert.Equal(FeedKinds.BoulderChanged, only.Kind);
        Assert.Equal(f.WallId, only.WallId);
        Assert.Null(only.Actor);
        Assert.Null(only.Data);
        Assert.Null(only.Hydrated);

        // The day, not when somebody was at the wall.
        Assert.Equal(new DateTimeOffset(changed.CreatedAt.UtcDateTime.Date.AddHours(12), TimeSpan.Zero), only.At);
        Assert.DoesNotContain(owner.Id.ToString(), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(owner.DisplayName, text, StringComparison.Ordinal);
        Assert.DoesNotContain(f.OtherWallId.ToString(), text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ASignedInStranger_OfAPublicWall_ReadsThePublicFeed_WithoutTheirOwnRows()
    {
        await using var f = await PublicFixtureAsync();
        var stranger = new User { Identifier = "passer-by@test", DisplayName = "Passer-by" };
        f.Caller = stranger;
        await f.CommitAsync(
            false,
            f.Row(FeedKinds.HoldChanged),
            f.Row(FeedKinds.TickMine, FeedAudience.User, stranger.Id),
            f.Row(FeedKinds.CommentAdded));

        var changes = FeedRouteFixture.Changes(await f.WallChangesAsync($"?after={Uri.EscapeDataString(await f.BeginningAsync())}"));

        Assert.Equal(new[] { FeedKinds.HoldChanged }, changes.Events.Select(e => e.Kind).ToArray());
    }

    [Fact]
    public async Task AChangeToAPrivateWall_NeverReachesAPublicReader_AndThePrivateWallHasNoPublicFeed()
    {
        await using var f = await PublicFixtureAsync();
        f.Caller = null;
        await f.CommitAsync(false, f.Row(FeedKinds.HoldChanged, wallId: f.OtherWallId), f.Row(FeedKinds.BoulderChanged, wallId: f.OtherWallId));

        var open = FeedRouteFixture.Changes(await f.WallChangesAsync($"?after={Uri.EscapeDataString(await f.BeginningAsync())}"));
        var closed = await f.WallChangesAsync(wallId: f.OtherWallId);

        Assert.Empty(open.Events);
        Assert.NotEqual(StatusCodes.Status200OK, closed.Response.StatusCode);
    }

    [Fact]
    public async Task OnceTheWallIsPrivateAgain_ThePublicReaderIsRefused()
    {
        await using var f = await PublicFixtureAsync();
        f.Caller = null;
        Assert.Equal(StatusCodes.Status200OK, (await f.WallChangesAsync()).Response.StatusCode);

        await SetPublicAsync(f, false);

        Assert.NotEqual(StatusCodes.Status200OK, (await f.WallChangesAsync()).Response.StatusCode);
    }

    [Fact]
    public async Task AKioskOfAnotherWall_AndAKey_GetNoPublicFeed()
    {
        await using var f = await PublicFixtureAsync();
        f.Caller = null;
        f.Principal = FeedRouteFixture.ApiKey();
        Assert.NotEqual(StatusCodes.Status200OK, (await f.WallChangesAsync()).Response.StatusCode);

        f.Principal = null;
        f.BindKiosk(f.OtherWallId);
        Assert.NotEqual(StatusCodes.Status200OK, (await f.WallChangesAsync()).Response.StatusCode);
    }

    [Fact]
    public async Task AMember_OfAPublicWall_KeepsTheirFeed_AndAShareLinkReadsNoMoreThanAnyVisitor()
    {
        await using var f = await PublicFixtureAsync();
        await f.CommitAsync(false, f.Row(FeedKinds.CommentAdded), f.Row(FeedKinds.HoldChanged));
        var after = $"after={Uri.EscapeDataString(await f.BeginningAsync())}";

        var member = FeedRouteFixture.Changes(await f.WallChangesAsync("?" + after));
        f.Caller = null;
        var shared = FeedRouteFixture.Changes(await f.WallChangesAsync($"?token={FeedRouteFixture.ShareToken}&{after}"));

        Assert.Equal(2, member.Events.Count);
        Assert.Equal(FeedKinds.HoldChanged, Assert.Single(shared.Events).Kind);
    }

    [Fact]
    public void PublicStreams_AreCappedPerWall_BelowTheShareLinkCap_WhoeverIsSignedIn()
    {
        var options = new FeedStreamOptions { MaxPublicPerWall = 2, MaxAnonymousPerWall = 5, MaxAnonymousPerAddress = 100 };
        var limits = new FeedStreamLimits(options);
        var wall = Guid.NewGuid();

        using var first = limits.TryAcquire(new FeedStreamClaim(null, wall, "a", IsPublicReader: true));
        using var second = limits.TryAcquire(new FeedStreamClaim(Guid.NewGuid(), wall, "b", IsPublicReader: true));
        using var third = limits.TryAcquire(new FeedStreamClaim(Guid.NewGuid(), wall, "c", IsPublicReader: true));
        using var shareLink = limits.TryAcquire(new FeedStreamClaim(null, wall, "d"));
        using var otherWall = limits.TryAcquire(new FeedStreamClaim(null, Guid.NewGuid(), "e", IsPublicReader: true));

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Null(third);
        Assert.NotNull(shareLink);
        Assert.NotNull(otherWall);
        Assert.True(new FeedStreamOptions().MaxPublicPerWall < new FeedStreamOptions().MaxAnonymousPerWall);
    }

    [Fact]
    public void APublicViewer_IsNotTheSameAsAShareLinkViewer()
    {
        Assert.False(FeedViewer.Public().SameAs(FeedViewer.Anonymous()));
        Assert.False(FeedViewer.Anonymous().SameAs(FeedViewer.Public()));
        Assert.True(FeedViewer.Public().SameAs(FeedViewer.Public()));
    }

    [Fact]
    public void SameAs_ComparesEveryPropertyOfAViewer()
    {
        // SameAs decides whether an open stream may go on. A property added to FeedViewer fails here until SameAs compares
        // it (or it is decided that it does not change what a stream delivers).
        var compared = new[]
        {
            nameof(FeedViewer.Audiences), nameof(FeedViewer.UserId), nameof(FeedViewer.MemberKinds),
            nameof(FeedViewer.IsRestingKiosk), nameof(FeedViewer.IsPublicReader), nameof(FeedViewer.IsSectionReader),
            nameof(FeedViewer.RunsGym), nameof(FeedViewer.IsSignalOnly), // the last follows from the two readers
        };

        var properties = typeof(FeedViewer).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name);

        Assert.Equal(compared.Order(), properties.Order());
        Assert.False(FeedViewer.Kiosk().SameAs(FeedViewer.KioskActing()));
        Assert.False(FeedViewer.Member(Guid.NewGuid()).SameAs(FeedViewer.Member(Guid.NewGuid())));
        Assert.False(FeedViewer.Anonymous().SameAs(FeedViewer.Kiosk()));

        // One pair per property that differs in that property alone.
        Assert.False(FeedViewer.Anonymous().SameAs(FeedViewer.KioskActing()));
        Assert.Empty(FeedViewer.Anonymous().MemberKinds);
        Assert.NotEmpty(FeedViewer.KioskActing().MemberKinds);
        Assert.False(FeedViewer.Anonymous().SameAs(FeedViewer.Public()));
        var reader = Guid.NewGuid();
        Assert.False(FeedViewer.Section(reader, runsGym: false).SameAs(FeedViewer.Section(reader, runsGym: true)));
        Assert.False(FeedViewer.Section(reader, runsGym: false).SameAs(new FeedViewer([FeedAudience.Wall], reader)));
        Assert.True(FeedViewer.Public().IsPublicReader);
        Assert.False(FeedViewer.Anonymous().IsPublicReader);
        Assert.True(FeedViewer.Anonymous().Audiences.SetEquals(FeedViewer.Public().Audiences));
    }

    /// <summary>The link was opened while the wall was private, so its stream carries comments.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AShareLinkStream_EndsWhenTheWallIsMadePublic_InsteadOfGoingOnUnderThePublicGrant(bool rotated)
    {
        await using var f = await PublicFixtureAsync();
        await SetPublicAsync(f, false);
        f.Caller = null;
        await using var run = FeedStreamRun.Open(f, $"?after={await f.BeginningAsync()}&token={FeedRouteFixture.ShareToken}");
        await f.CommitAsync(true, f.Row(FeedKinds.CommentAdded));
        await run.Body.WaitUntilAsync(b => b.Events.Count == 1);

        await SetPublicAsync(f, true);
        if (rotated)
        {
            await using var db = f.Harness.CreateContext();
            await db.Walls.Where(w => w.Id == f.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.ShareToken, "rotated"));
        }

        // The caller still has a grant (the wall is public), but not the one the stream was opened under.
        await f.CommitAsync(true, f.Row(FeedKinds.WallUpdated, entityId: f.WallId), f.Row(FeedKinds.CommentAdded));
        await run.EndedAsync();

        var bye = run.Body.Frames[^1];
        Assert.Equal(FeedStreamEvents.Bye, bye.Event);
        Assert.Equal(FeedStreamEvents.ByeAccess, JsonSerializer.Deserialize<FeedStreamBye>(bye.Data!, FeedJson.Options)!.Reason);
        Assert.Equal(1, run.Body.Events.Count(e => e.Kind == FeedKinds.CommentAdded));
    }

    [Fact]
    public async Task AnOpenPublicStream_ReceivesOnlySignalsOfListedKinds_WhileAMemberActs()
    {
        await using var f = await PublicFixtureAsync();
        f.Caller = null;
        var owner = f.Harness.Owner;
        await using var run = FeedStreamRun.Open(f, "?after=" + await f.BeginningAsync());
        var hold = f.Row(FeedKinds.HoldChanged, actor: owner.Id);
        hold.DataJson = $"{{\"by\":\"{owner.Id}\"}}";

        await f.CommitAsync(
            true,
            f.Row(FeedKinds.CommentAdded, actor: owner.Id),
            f.Row(FeedKinds.ActivityAdded, FeedAudience.Members, actor: owner.Id),
            f.Row(FeedKinds.UserProfile, actor: owner.Id, entityId: owner.Id),
            hold);
        await f.CommitAsync(true, f.Row(FeedKinds.VideoAdded, actor: owner.Id), f.Row(FeedKinds.BoulderChanged, actor: owner.Id));
        await run.Body.WaitUntilAsync(b => b.Events.Count == 2);

        Assert.Equal(new[] { FeedKinds.HoldChanged, FeedKinds.BoulderChanged }, run.Body.Events.Select(e => e.Kind).ToArray());
        Assert.All(run.Body.Events, e => Assert.Null(e.Actor));
        Assert.All(run.Body.Events, e => Assert.Null(e.Data));
        Assert.All(run.Body.Events, e => Assert.Null(e.Hydrated));
        Assert.DoesNotContain(owner.Id.ToString(), run.Body.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(owner.DisplayName, run.Body.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheDemoLeaderboard_IsNotOpenedByThePublicGrant_OnlyByTheShareToken()
    {
        await using var f = await PublicFixtureAsync();
        await using (var db = f.Harness.CreateContext())
        {
            await db.Walls.Where(w => w.Id == f.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsDemo, true));
        }

        f.Caller = null;
        var services = (await f.WallChangesAsync()).RequestServices;
        var progression = Substitute.For<Blocwerk.Core.Services.IProgressionService>();

        var withoutTheToken = await ShareWallReadEndpoints.LeaderboardAsync(
            f.WallId, "not-the-token", new DefaultHttpContext { RequestServices = services }, progression, default);
        var withTheToken = await ShareWallReadEndpoints.LeaderboardAsync(
            f.WallId, FeedRouteFixture.ShareToken, new DefaultHttpContext { RequestServices = services }, progression, default);

        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.NotFound>(withoutTheToken);
        Assert.IsNotType<Microsoft.AspNetCore.Http.HttpResults.NotFound>(withTheToken);
    }

    [Fact]
    public void OneAddress_HoldsOnlyASmallPartOfAWallsPublicStreams()
    {
        var limits = new FeedStreamLimits(new FeedStreamOptions());
        var wall = Guid.NewGuid();
        var held = Enumerable.Range(0, 6).Select(_ => limits.TryAcquire(new FeedStreamClaim(null, wall, "one", IsPublicReader: true))).ToList();

        Assert.Equal(4, held.Count(l => l is not null));
        Assert.NotNull(limits.TryAcquire(new FeedStreamClaim(null, wall, "another", IsPublicReader: true)));
        Assert.NotNull(limits.TryAcquire(new FeedStreamClaim(null, Guid.NewGuid(), "one", IsPublicReader: true)));
        Assert.True(new FeedStreamOptions().MaxPublicPerAddressAndWall * 4 <= new FeedStreamOptions().MaxPublicPerWall);
    }

    [Fact]
    public void PublicStreams_OfOneAddress_DoNotUseUpItsShareLinkAndKioskStreams()
    {
        var options = new FeedStreamOptions { MaxPublicPerAddressAndWall = 100, MaxPublicPerWall = 100 };
        var limits = new FeedStreamLimits(options);
        var held = Enumerable.Range(0, options.MaxAnonymousPerAddress)
            .Select(_ => limits.TryAcquire(new FeedStreamClaim(null, Guid.NewGuid(), "nat", IsPublicReader: true)))
            .ToList();
        Assert.All(held, Assert.NotNull);
        Assert.Null(limits.TryAcquire(new FeedStreamClaim(null, Guid.NewGuid(), "nat", IsPublicReader: true)));

        // A kiosk tablet (and a share link) behind the same address still gets its stream.
        Assert.NotNull(limits.TryAcquire(new FeedStreamClaim(null, Guid.NewGuid(), "nat")));
    }

    private static async Task<FeedRouteFixture> PublicFixtureAsync()
    {
        var f = new FeedRouteFixture();
        await f.StartAsync();
        await SetPublicAsync(f, true);
        return f;
    }

    private static async Task SetPublicAsync(FeedRouteFixture f, bool isPublic)
    {
        await using var db = f.Harness.CreateContext();
        (await db.Walls.FirstAsync(w => w.Id == f.WallId)).IsPublic = isPublic;
        await db.SaveChangesAsync();
    }
}
