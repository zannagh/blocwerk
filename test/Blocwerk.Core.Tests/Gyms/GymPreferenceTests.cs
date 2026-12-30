// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A person's starred gyms and remembered map filters.</summary>
public sealed class GymPreferenceTests
{
    [Fact]
    public async Task Stars_RoundTrip_AreIdempotent_AndAreOnlyTheCallers()
    {
        using var h = new WallTestHarness();
        var (me, other) = (await GymKit.AccountAsync(h, "me"), await GymKit.AccountAsync(h, "other"));
        var (first, _) = await GymKit.GymAsync(h, "Alpha");
        var (second, _) = await GymKit.GymAsync(h, "Beta");

        await As(h, me).SetFavouriteAsync(first, true);
        await As(h, me).SetFavouriteAsync(first, true);
        await As(h, me).SetFavouriteAsync(second, true);
        await As(h, other).SetFavouriteAsync(second, true);

        Assert.Equal([first, second], await As(h, me).FavouriteIdsAsync());
        Assert.Equal([second], await As(h, other).FavouriteIdsAsync());

        await As(h, me).SetFavouriteAsync(first, false);
        await As(h, me).SetFavouriteAsync(first, false);

        Assert.Equal([second], await As(h, me).FavouriteIdsAsync());
        Assert.Equal(2, await h.CreateContext().GymFavourites.CountAsync());
    }

    [Fact]
    public async Task AGymTheCallerMayNotRead_OrThatIsNotThere_IsRefusedForAStar_AndAStarOnItCanStillBeTakenBack()
    {
        using var h = new WallTestHarness();
        var (me, member, admin) = (await GymKit.AccountAsync(h, "me"), await GymKit.AccountAsync(h, "member"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        var (gymId, _) = await GymKit.GymAsync(h, "Hidden", (member, GymRole.Moderator));
        await As(h, me).SetFavouriteAsync(gymId, true);
        await GymKit.HideAsync(h, gymId);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => As(h, me).SetFavouriteAsync(Guid.NewGuid(), true));
        Assert.Equal(GymService.NotFoundMessage, refused.Message);
        await As(h, member).SetFavouriteAsync(gymId, true);
        await As(h, admin).SetFavouriteAsync(gymId, true);
        await As(h, me).SetFavouriteAsync(gymId, false);

        Assert.Empty(await As(h, me).FavouriteIdsAsync());
        Assert.Equal(2, await h.CreateContext().GymFavourites.CountAsync());

        var (other, _) = await GymKit.GymAsync(h, "Other");
        await GymKit.HideAsync(h, other);
        var hidden = await Assert.ThrowsAsync<InvalidOperationException>(() => As(h, me).SetFavouriteAsync(other, true));
        Assert.Equal(GymService.NotFoundMessage, hidden.Message);
        Assert.DoesNotContain(other, await As(h, me).FavouriteIdsAsync());
    }

    [Fact]
    public async Task TheFilter_RoundTrips_KeepsKnownColoursOnce_AndIsTheCallersAlone()
    {
        using var h = new WallTestHarness();
        var (me, other) = (await GymKit.AccountAsync(h, "me"), await GymKit.AccountAsync(h, "other"));
        var (gymId, _) = await GymKit.GymAsync(h);

        Assert.Null(await As(h, me).FilterAsync(gymId));
        await As(h, me).SaveFilterAsync(gymId, new GymFilterMemory(["red", "pink", "Red", "plaid", " blue ", "several"], " 6A ", "7A", "power"));
        await As(h, other).SaveFilterAsync(gymId, new GymFilterMemory([], null, "5C", null));

        var mine = await As(h, me).FilterAsync(gymId);
        Assert.Equal(["red", "pink", "blue", "several"], mine!.Colors);
        Assert.Equal(("6A", "7A", "power"), (mine.From, mine.To, mine.Like));
        var theirs = await As(h, other).FilterAsync(gymId);
        Assert.Equal((0, (string?)null, "5C"), (theirs!.Colors.Count, theirs.From, theirs.To));

        await As(h, me).SaveFilterAsync(gymId, new GymFilterMemory(["green"], null, null, null));

        var replaced = await As(h, me).FilterAsync(gymId);
        Assert.Equal(["green"], replaced!.Colors);
        Assert.Equal(((string?)null, (string?)null, (string?)null), (replaced.From, replaced.To, replaced.Like));
        Assert.Equal(2, await h.CreateContext().GymMapFilterMemories.CountAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEmptyOrNullFilter_RemovesTheRow(bool sendNull)
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");
        var (gymId, _) = await GymKit.GymAsync(h);
        await As(h, me).SaveFilterAsync(gymId, new GymFilterMemory(["red"], "6A", null, null));
        Assert.Single(await h.CreateContext().GymMapFilterMemories.ToListAsync());

        await As(h, me).SaveFilterAsync(gymId, sendNull ? null : new GymFilterMemory(["plaid", " "], " ", "", null));

        Assert.Empty(await h.CreateContext().GymMapFilterMemories.ToListAsync());
        Assert.Null(await As(h, me).FilterAsync(gymId));
    }

    [Fact]
    public async Task AFilterOnAGymTheCallerMayNotRead_IsRefused_ButCanBeTakenAway_AndATooLongGradeIsRefused()
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");
        var (gymId, _) = await GymKit.GymAsync(h);
        await As(h, me).SaveFilterAsync(gymId, new GymFilterMemory(["red"], null, null, null));
        await GymKit.HideAsync(h, gymId);

        await Assert.ThrowsAsync<InvalidOperationException>(() => As(h, me).SaveFilterAsync(gymId, new GymFilterMemory(["blue"], null, null, null)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => As(h, me).SaveFilterAsync(Guid.NewGuid(), new GymFilterMemory(["blue"], null, null, null)));
        await Assert.ThrowsAsync<UserFacingException>(() => As(h, me).SaveFilterAsync(gymId, new GymFilterMemory([], new string('6', GymMapFilterMemory.GradeMaxLength + 1), null, null)));
        Assert.Equal(["red"], (await As(h, me).FilterAsync(gymId))!.Colors);

        await As(h, me).SaveFilterAsync(gymId, null);

        Assert.Null(await As(h, me).FilterAsync(gymId));
    }

    [Fact]
    public async Task ATabletAndAnAnonymousCaller_AreRefused()
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns<User>(_ => throw new UnauthorizedAccessException("Not signed in"));

        await Assert.ThrowsAsync<KioskRestrictedException>(() => As(h, me, kiosk).FavouriteIdsAsync());
        await Assert.ThrowsAsync<KioskRestrictedException>(() => As(h, me, kiosk).SetFavouriteAsync(Guid.NewGuid(), true));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new GymPreferenceService(h.DbContextFactory, current).FavouriteIdsAsync());
    }

    internal static GymPreferenceService As(WallTestHarness h, User who, IKioskContext? kiosk = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GymPreferenceService(h.DbContextFactory, current, kiosk);
    }
}
