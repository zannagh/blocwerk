// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Contracts.Assets;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Which photos of a wall a share link, a visitor link and the tablet at the wall get: the current one, the earlier ones an
/// old boulder is shown on, and the gallery. A photo that is not live yet is the members' alone. The fixture's wall has a
/// live centre panel and another photo on the wall row itself.
/// </summary>
public sealed class LinkPhotoTests
{
    private static readonly byte[] Staged = [6, 6, 6, 6];

    private static readonly byte[] Earlier = [4, 4, 4];

    private static readonly byte[] OfTheRow = [1, 2, 3];

    [Theory]
    [InlineData("link")]
    [InlineData("visitor")]
    [InlineData("tablet")]
    [InlineData("tablet with a member picked")]
    public async Task ThePictureRoute_FindsTheCurrentPhoto_TheEarlierOnes_AndTheGallery(string who)
    {
        using var f = await WallAsync();
        var token = Become(f, who);

        Assert.Equal(StatusCodes.Status200OK, await StatusAsync(f, f.Seeded.Panel, token));
        Assert.Equal(StatusCodes.Status200OK, await StatusAsync(f, f.Seeded.ResetPhoto, token));
        Assert.Equal(StatusCodes.Status200OK, await StatusAsync(f, f.Seeded.Gallery, token));
        Assert.Equal(StatusCodes.Status404NotFound, await StatusAsync(f, f.Seeded.WallPhoto, token));
        Assert.Equal(StatusCodes.Status404NotFound, await StatusAsync(f, AssetRouteFixture.Hex(Staged), token));
    }

    [Fact]
    public async Task WithoutACentrePanel_ALinkGetsTheWallsOwnPhoto()
    {
        using var f = await WallAsync();
        await using (var db = f.Harness.CreateContext())
        {
            await db.WallPanels.ExecuteDeleteAsync();
        }

        var token = Become(f, "link");

        Assert.Equal(StatusCodes.Status200OK, await StatusAsync(f, f.Seeded.WallPhoto, token));
        Assert.Equal(OfTheRow, (await f.Harness.WallService.GetPhotoForGenerationByShareTokenAsync(f.Harness.WallId, token!, 1))!.Photo);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(99)]
    public async Task ThePhotoOfTheCurrentGeneration_IsTheCurrentPhoto(int generation)
    {
        using var f = await WallAsync();
        var walls = f.Harness.WallService;

        var photo = await walls.GetPhotoForGenerationByShareTokenAsync(f.Harness.WallId, AssetRouteFixture.ShareToken, generation);
        var tag = await walls.GetPhotoTagForGenerationAsync(f.Harness.WallId, AssetRouteFixture.ShareToken, generation);

        Assert.Equal(f.PanelBytes, photo!.Photo);
        Assert.Equal((f.PanelBytes.Length, f.Seeded.Panel), (tag!.Length, tag.Sha));
    }

    [Fact]
    public async Task AnOldBoulder_IsStillShownOnItsEarlierPhoto_ByLink()
    {
        using var f = await WallAsync();
        var walls = f.Harness.WallService;

        var photo = await walls.GetPhotoForGenerationByShareTokenAsync(f.Harness.WallId, AssetRouteFixture.ShareToken, 0);
        var tag = await walls.GetPhotoTagForGenerationAsync(f.Harness.WallId, AssetRouteFixture.ShareToken, 0);

        Assert.Equal(Earlier, photo!.Photo);
        Assert.Equal(f.Seeded.ResetPhoto, tag!.Sha);
        Assert.Equal(StatusCodes.Status200OK, await StatusAsync(f, tag.Sha!, Become(f, "link")));
    }

    [Fact]
    public async Task TheGallerysWallPhoto_IsTheCurrentPhoto()
    {
        using var f = await WallAsync();
        var images = f.Harness.WallImageService;
        var wallId = f.Harness.WallId;

        var item = (await images.GetGalleryAsync(wallId)).Single(i => i.Source == WallGallerySource.WallPhoto);
        var tag = await images.GetLegacyImageTagAsync(wallId, WallGallerySource.WallPhoto, wallId);
        var content = await images.GetLegacyImageContentAsync(wallId, WallGallerySource.WallPhoto, wallId);

        Assert.Equal((f.Seeded.Panel, (long)f.PanelBytes.Length), (item.Sha, item.SizeBytes));
        Assert.Equal(f.Seeded.Panel, tag!.Sha);
        Assert.Equal(f.PanelBytes, content!.Data);
    }

    [Theory]
    [InlineData("member", StatusCodes.Status200OK)]
    [InlineData("member on a link", StatusCodes.Status200OK)]
    [InlineData("link", StatusCodes.Status404NotFound)]
    [InlineData("visitor", StatusCodes.Status404NotFound)]
    [InlineData("tablet", StatusCodes.Status404NotFound)]
    [InlineData("tablet with a member picked", StatusCodes.Status404NotFound)]
    public async Task APhotoThatIsNotLiveYet_IsTheMembersAlone(string who, int expected)
    {
        using var f = await WallAsync();

        Assert.Equal(expected, await StagedStatusAsync(f, Become(f, who)));
    }

    [Fact]
    public async Task TheOfflineList_NamesWhatTheReaderGets()
    {
        using var f = new ManifestFixture();
        var s = await f.SeedAsync();

        var member = await f.GetAsync();
        f.Assets.Caller = null;
        var link = await f.GetAsync(AssetRouteFixture.ShareToken);
        f.BindKiosk();
        var tablet = await f.GetAsync();

        Assert.Contains(member!.Assets, a => a.Kind == ManifestAssetKinds.WallPhoto);
        foreach (var list in new[] { link!, tablet! })
        {
            Assert.DoesNotContain(list.Assets, a => a.Kind == ManifestAssetKinds.WallPhoto);
            Assert.Contains(list.Assets, a => a.Sha == s.Panel);
            Assert.Contains(list.Assets, a => a.Sha == s.ResetPhoto);
            Assert.Contains(list.Assets, a => a.Sha == s.Gallery);
        }
    }

    private static async Task<AssetRouteFixture> WallAsync()
    {
        var f = new AssetRouteFixture();
        await f.SeedAsync();
        await using var db = f.Harness.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == f.Harness.WallId)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.CurrentGeneration, 1));
        await db.WallPanels.Where(p => p.Id == f.Seeded.PanelId).ExecuteUpdateAsync(s => s
            .SetProperty(p => p.StagedPhoto, Staged)
            .SetProperty(p => p.StagedPhotoSha256, ContentHash.Of(Staged))
            .SetProperty(p => p.StagedPhotoContentType, "image/jpeg"));
        return f;
    }

    /// <summary>Makes the caller <paramref name="who"/>; returns the share token they carry, if any.</summary>
    private static string? Become(AssetRouteFixture f, string who)
    {
        f.Caller = who.Contains("member", StringComparison.Ordinal) ? f.Harness.Owner : null;
        if (who.StartsWith("tablet", StringComparison.Ordinal))
        {
            f.BindKiosk(f.Harness.WallId);
        }

        if (who == "visitor")
        {
            f.Kiosk.VisitorWallId.Returns(f.Harness.WallId);
        }

        return who.Contains("link", StringComparison.Ordinal) ? AssetRouteFixture.ShareToken : null;
    }

    private static async Task<int> StatusAsync(AssetRouteFixture f, string sha, string? token) =>
        (await f.GetAsync(f.Harness.WallId, sha, token: token)).Response.StatusCode;

    private static async Task<int> StagedStatusAsync(AssetRouteFixture f, string? token)
    {
        var panels = Substitute.For<IWallPanelService>();
        panels.GetPanelStagedPhotoTagAsync(f.Harness.WallId, f.Seeded.PanelId).Returns(new WallPhotoTag(Staged.Length, "image/jpeg", 1, false));
        panels.GetPanelStagedPhotoAsync(f.Harness.WallId, f.Seeded.PanelId).Returns(new WallPhoto(Staged, "image/jpeg"));
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        f.AddServices(builder.Services);
        builder.Services.AddSingleton(panels);
        builder.Services.AddSingleton(f.Harness.WallService);
        await using var app = builder.Build();
        app.MapWallPanelPhotos();
        var endpoint = ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText!.EndsWith("/staged-photo", StringComparison.Ordinal));

        var http = new DefaultHttpContext { RequestServices = app.Services, User = new ClaimsPrincipal(new ClaimsIdentity()) };
        http.Request.Method = HttpMethods.Get;
        http.Request.RouteValues["wallId"] = f.Harness.WallId.ToString();
        http.Request.RouteValues["panelId"] = f.Seeded.PanelId.ToString();
        if (token is not null)
        {
            http.Request.QueryString = new QueryString("?token=" + Uri.EscapeDataString(token));
        }

        http.Response.Body = new MemoryStream();
        await endpoint.RequestDelegate!(http);
        return http.Response.StatusCode;
    }
}
