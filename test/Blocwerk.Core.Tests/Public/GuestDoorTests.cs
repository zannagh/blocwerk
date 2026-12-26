// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Layout;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Endpoints;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>The guest's way in and the Browse page behind it, by what there is to see: public walls, gyms, both or neither.</summary>
public sealed class GuestDoorTests
{
    private const string Button = "Continue as a guest";

    [Theory]
    [InlineData(true, false, "Look at gyms without an account")]
    [InlineData(false, true, "Look at public walls without an account")]
    [InlineData(true, true, "Look at gyms and public walls without an account")]
    public async Task TheButtonSaysWhatThereIs(bool gym, bool wall, string line)
    {
        using var h = new WallTestHarness();
        var (services, guests) = await SeedAsync(h, gym, wall);

        Assert.True(guests.Available);
        var entry = await EntryAsync(services);
        Assert.Contains($"href=\"/public/walls\">{Button}</a>", entry);
        Assert.Contains(line, entry);
    }

    [Fact]
    public async Task AHiddenGymIsNoWayIn()
    {
        using var h = new WallTestHarness();
        var (services, guests) = await SeedAsync(h, gym: true, hidden: true);

        Assert.False(guests.Available);
        Assert.False(guests.HasGyms);
        Assert.DoesNotContain(Button, await EntryAsync(services));
    }

    [Fact]
    public async Task WithTheSwitchOffThereIsNoWayIn()
    {
        using var h = new WallTestHarness();
        var (services, guests) = await SeedAsync(h, gym: true, wall: true, enabled: false);

        Assert.False(guests.Available);
        Assert.DoesNotContain(Button, await EntryAsync(services));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NeitherAKioskNorAVisitLinkSessionIsOfferedTheWayIn(bool kiosk)
    {
        using var h = new WallTestHarness();
        var (services, _) = await SeedAsync(h, gym: true);
        var context = Substitute.For<IKioskContext>();
        context.IsKiosk.Returns(kiosk);
        context.VisitorWallId.Returns(kiosk ? null : Guid.NewGuid());
        services.AddSingleton(context);

        Assert.DoesNotContain(Button, await EntryAsync(services));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task BrowseShowsOnlyThePartsThatHaveSomething(bool gym, bool wall)
    {
        using var h = new WallTestHarness();
        var (services, _) = await SeedAsync(h, gym, wall);

        var page = await GuestWallsTests.ListAsync(services);

        Assert.Contains(">Browse</h1>", page);
        Assert.Equal(wall, page.Contains("<h2>Public walls</h2>", StringComparison.Ordinal));
        Assert.Equal(gym, page.Contains("<h2>Gyms</h2>", StringComparison.Ordinal));
        Assert.Equal(gym, page.Contains("Blockhaus", StringComparison.Ordinal));
        Assert.Equal(!gym && !wall, page.Contains("Nothing is public yet.", StringComparison.Ordinal));
        if (gym && wall)
        {
            Assert.True(page.IndexOf(">Public walls</h2>", StringComparison.Ordinal) < page.IndexOf(">Gyms</h2>", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task ALaterPageOfWallsHasNoGyms()
    {
        using var h = new WallTestHarness();
        var (services, _) = await SeedAsync(h, gym: true);

        var page = await GuestWallsTests.ListAsync(services, page: 1);

        Assert.DoesNotContain("Blockhaus", page);
        Assert.DoesNotContain("Nothing is public yet.", page);
    }

    [Fact]
    public async Task AHiddenGymIsNeverListed()
    {
        using var h = new WallTestHarness();
        var (services, _) = await SeedAsync(h, gym: true, hidden: true);

        Assert.DoesNotContain("Blockhaus", await GuestWallsTests.ListAsync(services));
    }

    [Fact]
    public async Task TheGuestBarHasTheFourTabs_ActivityAndProfileThroughTheSignIn()
    {
        var bar = await PublicPageLookTests.RenderAsync<GuestTabBar>(null, new());

        var places = new[]
        {
            "href=\"/public/walls\" class=\"nav-item\" data-nav-also=\"/public/gyms\"", "href=\"/account/login?returnUrl=%2Factivity\"",
            "href=\"/tools\"", "href=\"/account/login?returnUrl=%2Fprofile\"",
        }.Select(link => bar.IndexOf(link, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, places);
        Assert.Equal(places.Order(), places);
    }

    private static Task<string> EntryAsync(IServiceCollection services) =>
        PublicPageLookTests.RenderAsync<GuestEntry>(null, new(), services);

    private static async Task<(IServiceCollection Services, GuestWalls Guests)> SeedAsync(
        WallTestHarness h, bool gym = false, bool wall = false, bool hidden = false, bool enabled = true)
    {
        if (wall)
        {
            await PublicWallListTests.SeedAsync(h, "Board");
        }

        if (gym)
        {
            await using var db = h.RootContextFactory.CreateDbContext();
            var owner = new User { Identifier = "gym@test", DisplayName = "Gym owner" };
            db.AddRange(owner, new Gym { Name = "Blockhaus", Address = "Musterstr. 1, Freiburg", OwnerId = owner.Id, IsHidden = hidden });
            await db.SaveChangesAsync();
        }

        var (services, guests) = GuestWallsTests.Services(h, enabled: enabled);
        await guests.RefreshAsync(default);
        return (services, guests);
    }
}
