// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Tests.OverlaySnapshots;
using Blocwerk.Shared.Ui.Overlay;

namespace Blocwerk.Core.Tests;

/// <summary>The boulder page's hold products (shared by the Server and the offline client): grouped, counted, linked safely.</summary>
public sealed class BoulderHoldProductsRenderTests
{
    [Fact]
    public async Task EachProduct_IsListedOnce_WithItsCount_PictureAndASafeBuyLink()
    {
        var jug = new HoldsDocumentProduct(Guid.NewGuid(), "Euro Holds", "Jug", "https://example.com/jug", "ab12", WallImageSha: "ab12");
        var crimp = new HoldsDocumentProduct(Guid.NewGuid(), "Euro Holds", "Crimp", null, null);

        var html = await OverlaySnapshotRenderer.RenderAsync<BoulderHoldProducts>(new()
        {
            [nameof(BoulderHoldProducts.Products)] = new[] { jug, crimp },
            [nameof(BoulderHoldProducts.HoldProducts)] = new Guid?[] { jug.Id, null, jug.Id, crimp.Id },
        });

        Assert.Contains("Euro Holds · Crimp", html);
        Assert.Contains("×2", html);
        Assert.Contains($"/api/hold-products/{jug.Id}/image?v=ab12", html);
        Assert.Contains("rel=\"noopener noreferrer nofollow\"", html);
        Assert.Single(html.Split("<a ").Skip(1));
        Assert.True(html.IndexOf("Crimp", StringComparison.Ordinal) < html.IndexOf("Jug", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NoProducts_DrawsNothing()
    {
        var html = await OverlaySnapshotRenderer.RenderAsync<BoulderHoldProducts>(new()
        {
            [nameof(BoulderHoldProducts.Products)] = null,
            [nameof(BoulderHoldProducts.HoldProducts)] = new Guid?[] { null },
        });

        Assert.DoesNotContain("<section", html);
    }

    [Fact]
    public async Task APullArrow_IsDrawnOnlyWithADirection()
    {
        var html = await OverlaySnapshotRenderer.RenderAsync<HoldPullArrow>(new()
        {
            [nameof(HoldPullArrow.X)] = 0.5,
            [nameof(HoldPullArrow.Y)] = 0.5,
            [nameof(HoldPullArrow.Radius)] = 0.02,
            [nameof(HoldPullArrow.Pull)] = new DocumentPoint(0, 0.04),
        });
        var none = await OverlaySnapshotRenderer.RenderAsync<HoldPullArrow>(new() { [nameof(HoldPullArrow.Pull)] = null });

        Assert.Contains("class=\"hold-pull\"", html);
        Assert.Contains("<polyline", html);
        Assert.DoesNotContain("hold-pull", none);
    }
}
