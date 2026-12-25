// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;
using Blocwerk.Web.Components.Pages.Walls;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>The 3D page of a public wall as the app opens it for a visitor: without the ways to the site's other pages.</summary>
public sealed class Visitor3DInAppTests
{
    private const string Back = "Back to wall";
    private const string Mark = "wall3d-in-app";

    [Theory]
    [InlineData("", true)]
    [InlineData("?frame=other", true)]
    [InlineData("?frame=app", false)]
    public async Task OnlyTheAppsFrame_LeavesOutTheWayBack(string query, bool offered)
    {
        using var w = await VisitorContentWorld.CreateAsync();

        var html = (await GuestPageRenderTests.RenderAsync<Wall3D>(w, VisitorContentWorld.Nobody(), GuestPageRenderTests.Route(w), query: query)).Html;

        Assert.Contains("no measured 3D model yet", html, StringComparison.Ordinal);
        Assert.Equal(offered, html.Contains(Back, StringComparison.Ordinal));
        Assert.Equal(!offered, html.Contains(Mark, StringComparison.Ordinal));
    }

    /// <summary>The site's own bar must not come back when the view ends: the app stays around it.</summary>
    [Fact]
    public async Task AViewThatEnds_KeepsTheAppsFrame()
    {
        using var w = await VisitorContentWorld.CreateAsync();

        var html = (await GuestPageRenderTests.RenderAsync<Wall3D>(
            w, VisitorContentWorld.Nobody(), GuestPageRenderTests.Route(w), budget: Substitute.For<IGuestReadBudget>(), query: "?frame=app")).Html;

        Assert.Contains("Too many page loads from this address", html, StringComparison.Ordinal);
        Assert.Contains(Mark, html, StringComparison.Ordinal);
    }

    /// <summary>Without a connection the page would go on to the simple page, which has the site's own ways around it.</summary>
    [Theory]
    [InlineData("", true)]
    [InlineData("?frame=app", false)]
    public async Task InTheApp_ThePageNeverGoesOnToTheSimplePage(string query, bool goesOn)
    {
        using var w = await VisitorContentWorld.CreateAsync();

        var html = (await GuestPageRenderTests.RenderAsync<Wall3D>(
            w, VisitorContentWorld.Nobody(), GuestPageRenderTests.Route(w), interactive: false, query: query)).Html;

        Assert.Equal(goesOn, html.Contains("bw-public-fallback", StringComparison.Ordinal));
    }
}
