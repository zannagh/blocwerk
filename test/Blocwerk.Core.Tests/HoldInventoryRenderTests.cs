// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Tests.OverlaySnapshots;
using Blocwerk.Shared.Ui.Inventory;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The hold inventory list (the Server page's and the offline client's): a picture and a buy link only where the holds
/// document carries them, a safe link, the totals, the rest without a product, and the editor link for editors only.
/// </summary>
public sealed class HoldInventoryRenderTests
{
    private static readonly WallDocumentPanel Centre = new(Guid.NewGuid(), 0, 0, 0, null, "image/jpeg");
    private static readonly WallDocumentPanel Left = new(Guid.NewGuid(), -1, 0, 0, null, "image/jpeg");

    [Fact]
    public async Task AnApprovedProduct_ShowsItsPictureAndASafeBuyLink_AWaitingOne_OnlyItsName()
    {
        // The document lists a product that isn't approved by its name only: no picture, no link.
        var approved = new HoldsDocumentProduct(Guid.NewGuid(), "Euro Holds", "Jug", "https://example.com/jug", "ab12", WallImageSha: "ab12");
        var waiting = new HoldsDocumentProduct(Guid.NewGuid(), "Euro Holds", "Sloper", null, null);

        var html = await RenderAsync(HoldInventoryTests.Document([(approved, Centre), (approved, Left), (waiting, Centre)]));

        Assert.Contains($"/api/hold-products/{approved.Id}/image?v=ab12", html);
        Assert.DoesNotContain($"/api/hold-products/{waiting.Id}/image", html);
        Assert.Contains("Euro Holds · Sloper", html);
        Assert.Single(html.Split("class=\"hi-buy\"").Skip(1));
        Assert.Contains("rel=\"noopener noreferrer nofollow\"", html);
        Assert.Contains("3 holds · 2 products · 1 manufacturer", html);
        Assert.Contains("<span class=\"hi-panel\">Centre panel 1</span>", html);
        Assert.True(html.IndexOf("Centre panel 1", StringComparison.Ordinal) < html.IndexOf("Left panel 1", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com/jug")]
    [InlineData("example.com/jug")]
    public async Task ALinkThatIsNoWebAddress_IsNotDrawn(string url)
    {
        var product = new HoldsDocumentProduct(Guid.NewGuid(), "Euro Holds", "Jug", url, null);

        var html = await RenderAsync(HoldInventoryTests.Document([(product, Centre)]));

        Assert.DoesNotContain("hi-buy", html);
        Assert.DoesNotContain(url, html);
    }

    [Fact]
    public async Task HoldsWithoutAProduct_AreCounted_WithTheEditorLink_OnlyForAWallEditor()
    {
        var document = HoldInventoryTests.Document([(null, Centre), (null, Centre)]);

        var viewer = await RenderAsync(document);
        var editor = await RenderAsync(document, editorHref: "/walls/w");

        Assert.Contains("No product yet", viewer);
        Assert.Contains("2 holds", viewer);
        Assert.DoesNotContain("wall editor", viewer);
        Assert.Contains("href=\"/walls/w\"", editor);
        Assert.Contains("Set products in the wall editor", editor);
    }

    [Fact]
    public async Task AWallWithoutHolds_SaysSo()
    {
        var html = await RenderAsync(HoldInventoryTests.Document([]));

        Assert.Contains("This wall has no holds yet.", html);
        Assert.DoesNotContain("hold-inventory\"", html);
    }

    private static Task<string> RenderAsync(HoldsDocument document, string? editorHref = null) =>
        OverlaySnapshotRenderer.RenderAsync<HoldInventoryList>(new()
        {
            [nameof(HoldInventoryList.Holds)] = document,
            [nameof(HoldInventoryList.Panels)] = new[] { Centre, Left },
            [nameof(HoldInventoryList.EditorHref)] = editorHref,
        });
}
