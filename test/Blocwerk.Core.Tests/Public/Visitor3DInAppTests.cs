// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Pages.Walls;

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
}
