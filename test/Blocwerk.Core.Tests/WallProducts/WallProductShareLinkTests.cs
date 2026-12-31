// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.Tests.OverlaySnapshots;
using Blocwerk.Shared.Ui.Overlay;
using Blocwerk.Shared.Ui.Inventory;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>Somebody who opened a wall by its share link, without an account, sees the wall's products and pictures.</summary>
public sealed class WallProductShareLinkTests
{
    private const string Token = "share me";

    [Fact]
    public async Task TheBoulderPagesProducts_ShowTheWallsVersion_AndItsPictureWithTheToken()
    {
        using var s = await SharedSceneAsync();
        var sha = (await s.ChangeAsync(s.H.WallId, new WallProductEdit
        {
            Image = FieldUpdate<byte[]?>.Set(Picture(SkiaSharp.SKColors.Red)),
            BuyUrl = FieldUpdate<string?>.Set("https://ours.example/"),
        })).WallImageSha;
        s.H.ActingUser = null!;

        var html = await PanelAsync(s);

        Assert.Contains($"wall={s.H.WallId}&amp;v={sha}&amp;token=share%20me", html);
        Assert.Contains("https://ours.example/", html);
    }

    [Fact]
    public async Task AWaitingProductsPicture_ShowsOnlyOnTheSharedWallItWasAddedOn()
    {
        using var s = await SharedSceneAsync();
        await using (var db = s.H.DbContextFactory.CreateDbContext())
        {
            db.CurrentUserId = Guid.Empty;
            var product = await db.HoldProducts.SingleAsync();
            (product.Approval, product.CreatedOnWallId) = (HoldApproval.Waiting, s.H.WallId);
            product.Image = Picture(SkiaSharp.SKColors.Blue);
            product.ImageContentType = "image/jpeg";
            product.ImageSha256 = System.Security.Cryptography.SHA256.HashData(product.Image);
            await db.SaveChangesAsync();
        }

        s.H.ActingUser = null!;
        var view = (await s.Walls().GetAsync(s.H.WallId, s.ProductId, Token))!;

        Assert.NotNull(await s.Walls().PictureAsync(s.H.WallId, s.ProductId, view.WallImageSha!, Token));
        Assert.Null(await s.Walls().PictureAsync(s.OtherWallId, s.ProductId, view.WallImageSha!, Token));
    }

    [Fact]
    public async Task TheSharedLists_PutTheTokenOnAWallsPictureAddress_NotOnTheSharedOne()
    {
        var wall = Guid.NewGuid();
        var own = new HoldsDocumentProduct(Guid.NewGuid(), "Euro Holds", "Jug", null, null, WallImageSha: "cd34");
        var shared = new HoldsDocumentProduct(Guid.NewGuid(), "Euro Holds", "Crimp", null, "ab12", WallImageSha: "ab12");

        var html = await OverlaySnapshotRenderer.RenderAsync<BoulderHoldProducts>(new()
        {
            [nameof(BoulderHoldProducts.Products)] = new[] { own, shared },
            [nameof(BoulderHoldProducts.HoldProducts)] = new Guid?[] { own.Id, shared.Id },
            [nameof(BoulderHoldProducts.WallId)] = wall,
            [nameof(BoulderHoldProducts.ShareToken)] = "t",
        });

        Assert.Contains($"/api/hold-products/{own.Id}/image?wall={wall}&amp;v=cd34&amp;token=t\"", html);
        Assert.Contains($"/api/hold-products/{shared.Id}/image?v=ab12\"", html);
    }

    [Fact]
    public async Task TheInventoryList_PutsTheTokenOnAWallsPictureAddress()
    {
        var product = new HoldsDocumentProduct(Guid.NewGuid(), "Euro Holds", "Jug", null, null, WallImageSha: "cd34");
        var holds = new HoldsDocument(
            1,
            Guid.NewGuid(),
            1,
            [new HoldsDocumentHold(Guid.NewGuid(), null, 1, 0.5, 0.5, 0.02, null, "Jug", null, false, false, false, null, null, null, null, Product: product.Id)],
            [product]);

        var html = await OverlaySnapshotRenderer.RenderAsync<HoldInventoryList>(new()
        {
            [nameof(HoldInventoryList.Holds)] = holds,
            [nameof(HoldInventoryList.ShareToken)] = "t",
        });

        Assert.Contains("&amp;v=cd34&amp;token=t\"", html);
    }

    private static async Task<WallProductScene> SharedSceneAsync()
    {
        var s = await WallProductScene.CreateAsync();
        await using var db = s.H.DbContextFactory.CreateDbContext();
        db.CurrentUserId = Guid.Empty;
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == s.H.WallId).ExecuteUpdateAsync(x => x.SetProperty(w => w.ShareToken, Token));
        return s;
    }

    private static async Task<string> PanelAsync(WallProductScene s)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IHoldProductService>(HoldProductServiceTests.Service(s.H));
        services.AddSingleton<IWallHoldProductService>(s.Walls());
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<BoulderHoldProductsPanel>(
            ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(BoulderHoldProductsPanel.WallId)] = s.H.WallId,
                [nameof(BoulderHoldProductsPanel.ShareToken)] = Token,
                [nameof(BoulderHoldProductsPanel.ProductIds)] = new Guid?[] { s.ProductId },
            }))).ToHtmlString());
    }
}
