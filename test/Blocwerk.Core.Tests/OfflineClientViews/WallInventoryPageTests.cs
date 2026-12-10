// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Client.Pages;
using Blocwerk.Contracts.Documents;
using static Blocwerk.Core.Tests.OfflineClientStore.StoreWorld;
using static Blocwerk.Core.Tests.OfflineClientViews.ViewWorld;

namespace Blocwerk.Core.Tests.OfflineClientViews;

/// <summary>
/// The offline hold inventory: the cached holds document grouped as on the Server, for a member's device, a share link
/// and a tablet alike; no link into the editor; a device without the holds says they are not saved.
/// </summary>
public sealed class WallInventoryPageTests
{
    [Theory]
    [InlineData(UserA, null)]
    [InlineData(Anon, "tok")]
    [InlineData(Kiosk, null)]
    public async Task ShowsTheCachedHolds_ByProduct_WithWhereTheyAre(string partition, string? token)
    {
        var path = token is null ? $"walls/{Wall}/inventory" : $"walls/{Wall}/shared/{token}/inventory";
        await using var view = await ViewHarness.StartAsync(CachedDevice(partition), path);
        var html = await RenderAsync(view, token);

        Assert.Contains("The Attic: hold inventory", html, StringComparison.Ordinal);
        Assert.Contains("3 holds · 0 products · 0 manufacturers", html, StringComparison.Ordinal);
        Assert.Contains("No product yet", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"hi-panel\">Centre panel 2</span>", html, StringComparison.Ordinal);
        Assert.Contains("<span class=\"hi-panel\">Right panel 1</span>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("wall editor", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"{Blocwerk.Client.ClientRoutes.WallLink(Wall, token)}\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeviceWithoutTheHolds_SaysTheyAreNotSaved_NeverThatTheWallHasNone()
    {
        await using var view = await ViewHarness.StartAsync(PartialDevice(UserA, DataDocumentKinds.Wall), $"walls/{Wall}/inventory");
        var html = await RenderAsync(view);

        Assert.Contains("The holds of this wall are not saved on this device.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("no holds yet", html, StringComparison.Ordinal);
    }

    private static Task<string> RenderAsync(ViewHarness view, string? token = null) =>
        view.RenderAsync<WallInventoryPage>(new() { ["WallId"] = Wall, ["ShareToken"] = token });
}
