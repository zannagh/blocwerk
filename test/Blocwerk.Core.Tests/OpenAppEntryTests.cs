// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary><c>/open</c>, where the installed apps start, and the manifest that names it.</summary>
public class OpenAppEntryTests
{
    [Theory]
    [InlineData(false, true, "/public/walls")]
    [InlineData(true, true, "/walls")]
    [InlineData(false, false, "/walls")]
    public async Task AGuestStartsWhereThereIsSomethingToBrowse_EverybodyElseAtTheWalls(bool signedIn, bool publicWalls, string target)
    {
        Assert.Equal(target, await OpenAsync(signedIn, publicWalls, Substitute.For<IKioskContext>()));
    }

    [Fact]
    public async Task ATablet_StartsAtTheWalls()
    {
        Assert.Equal("/walls", await OpenAsync(signedIn: false, publicWalls: true, new TabletKioskContext(Guid.NewGuid())));
    }

    [Fact]
    public async Task AVisit_StartsAtTheWalls()
    {
        var visit = Substitute.For<IKioskContext>();
        visit.VisitorWallId.Returns(Guid.NewGuid());

        Assert.Equal("/walls", await OpenAsync(signedIn: false, publicWalls: true, visit));
    }

    [Fact]
    public void TheManifestStartsAtOpen_AndStaysTheAppItWas()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "Blocwerk.slnx")))
        {
            root = root.Parent;
        }

        using var manifest = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root.FullName, "src", "Blocwerk.Web", "wwwroot", "manifest.webmanifest")));

        Assert.Equal("/open", manifest.RootElement.GetProperty("start_url").GetString());

        // Without an id the start address is the app's identity, and it was /walls: installed apps must stay this app.
        Assert.Equal("/walls", manifest.RootElement.GetProperty("id").GetString());
    }

    private static async Task<string> OpenAsync(bool signedIn, bool publicWalls, IKioskContext kiosk)
    {
        using var h = new WallTestHarness();
        await PublicWallListTests.SeedAsync(h, "Board");
        var (_, guests) = GuestWallsTests.Services(h, enabled: publicWalls);
        await guests.RefreshAsync(default);
        var http = new DefaultHttpContext();
        if (signedIn)
        {
            http.User = new ClaimsPrincipal(new ClaimsIdentity("test"));
        }

        var controller = new OpenAppController(guests, kiosk) { ControllerContext = new ControllerContext { HttpContext = http } };

        var redirect = Assert.IsType<RedirectResult>(await controller.Get());

        Assert.False(redirect.Permanent);
        Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
        return redirect.Url;
    }
}
