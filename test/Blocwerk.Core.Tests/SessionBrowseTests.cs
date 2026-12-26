// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Where Browse leads while a session runs.</summary>
public sealed class SessionBrowseTests
{
    private static readonly Guid Place = Guid.NewGuid();
    private static readonly Guid Boulder = Guid.NewGuid();
    private static readonly ClimbingSession OnWall = new() { WallId = Place };
    private static readonly ClimbingSession InGym = new() { GymId = Place };

    [Fact]
    public void TheBrowser_IsThePlaceOfTheSession_AndAllWallsWithoutOne()
    {
        Assert.Equal($"/walls/{Place}?view=boulders", SessionBrowse.BrowserOf(OnWall));
        Assert.Equal($"/gyms/{Place}", SessionBrowse.BrowserOf(InGym));
        Assert.Equal("/walls", SessionBrowse.BrowserOf(new ClimbingSession()));
        Assert.Equal("/walls", SessionBrowse.BrowserOf(null));
    }

    [Fact]
    public void TheLastBoulder_IsKeptForEachPlace_AndOneLookedAtElsewhereDoesNotReplaceIt()
    {
        var browse = new SessionBrowse();
        Assert.Null(browse.LastIn(OnWall));

        browse.Look($"/walls/{Place}/boulders/{Guid.NewGuid()}");
        browse.Look($"/walls/{Place}/boulders/{Boulder}");
        browse.Look($"/walls/{Guid.NewGuid()}/boulders/{Guid.NewGuid()}");

        Assert.Equal(Boulder, browse.LastIn(OnWall));
        Assert.Null(browse.LastIn(InGym));
        Assert.Null(browse.LastIn(new ClimbingSession()));
        Assert.Null(browse.LastIn(null));
        Assert.Equal($"/walls/{Place}/boulders/{Boulder}", SessionBrowse.BoulderHref(OnWall, Boulder));

        browse.Look($"/gyms/{Place}/boulders/{Boulder}");
        Assert.Equal(Boulder, browse.LastIn(InGym));
        Assert.Equal($"/gyms/{Place}/boulders/{Boulder}", SessionBrowse.BoulderHref(InGym, Boulder));
    }

    [Theory]
    [InlineData("/boulders/create")]
    [InlineData("/boulders/{0}/revise")]
    [InlineData("/boulders/{0}/shared/token")]
    [InlineData("")]
    public void OnlyABouldersOwnPage_Counts(string rest)
    {
        var browse = new SessionBrowse();
        browse.Look($"/walls/{Place}{string.Format(System.Globalization.CultureInfo.InvariantCulture, rest, Boulder)}");
        Assert.Null(browse.LastIn(OnWall));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task TheLinkToAllWalls_IsThereDuringASessionOnTheWall_ButNeverOnATablet(bool isKiosk, bool isShown)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(isKiosk);
        Dictionary<string, object?> parameters = new() { [nameof(SessionWallsLink.WallId)] = h.WallId };
        Assert.DoesNotContain("All walls", (await RenderAsync()).Html, StringComparison.Ordinal);

        await GymKit.SessionsAs(h, h.Owner).StartSessionAsync(h.WallId);

        Assert.Equal(isShown, (await RenderAsync()).Html.Contains("All walls", StringComparison.Ordinal));

        Task<GymPageKit> RenderAsync() => GymPageKit.RenderAsync<SessionWallsLink>(h, h.Owner, $"walls/{h.WallId}", parameters, kiosk: kiosk);
    }

    [Theory]
    [InlineData("/walls", true)]
    [InlineData("/walls/x/boulders/y", true)]
    [InlineData("/gyms/x", true)]
    [InlineData("/activity", false)]
    [InlineData("/session", false)]
    [InlineData("/", false)]
    public void BrowseIsTheTab_OfWallsAndGyms(string path, bool isBrowsing) => Assert.Equal(isBrowsing, SessionBrowse.IsBrowsing(path));
}
