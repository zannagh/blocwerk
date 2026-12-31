// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Pages.Administration;
using Blocwerk.Web.Components.Pages.Walls;

namespace Blocwerk.Core.Tests;

/// <summary>The new-wall page at the limit, and the app admins' list of requests for another wall.</summary>
public sealed class WallRequestPagesTests
{
    [Fact]
    public async Task AtTheLimit_TheNewWallPageAsks_AndAnAdminAllowsOneMore()
    {
        using var h = new WallTestHarness();
        var (sam, admin) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "admin", appAdmin: true));
        await HomeWallLimitTests.Walls(h, sam).CreateWallAsync("One", null);

        var free = await GymPageKit.RenderAsync<WallCreate>(h, sam, "walls/create", walls: h.WallService, allowances: WallRequestTests.ServiceAs(h, sam));
        Assert.Contains("Wall name", free.Html, StringComparison.Ordinal);
        await HomeWallLimitTests.Walls(h, sam).CreateWallAsync("Two", null);

        var full = await GymPageKit.RenderAsync<WallCreate>(h, sam, "walls/create", walls: h.WallService, allowances: WallRequestTests.ServiceAs(h, sam));
        Assert.Contains("For another one, ask here.", full.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Wall name", full.Html, StringComparison.Ordinal);
        await WallRequestTests.ServiceAs(h, sam).AskAsync("A cellar board.");

        var list = await GymPageKit.RenderAsync<WallRequests>(h, admin, "administration/gym-requests", allowances: WallRequestTests.ServiceAs(h, admin));
        Assert.Contains("A cellar board.", list.Html, StringComparison.Ordinal);
        var page = list.The<WallRequests>();
        await page.ApproveAsync(Assert.Single(page.Waiting!).Id);
        Assert.Empty(page.Waiting!);
        Assert.Equal(WallRequestStatus.Approved, (await WallRequestTests.ServiceAs(h, sam).MineAsync()).Request!.Status);
    }
}
