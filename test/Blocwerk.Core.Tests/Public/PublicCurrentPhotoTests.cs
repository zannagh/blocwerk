// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Public;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Pages.Public;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// Everybody who is no member of a public wall sees the wall's current photo, the one on the wall's page: in the list, in
/// the documents, in a link preview, in a gym's walls, and as the only photos the picture route finds for them. The
/// fixture's wall has a live centre panel and another photo on the wall row itself.
/// </summary>
public sealed class PublicCurrentPhotoTests
{
    [Fact]
    public async Task TheListOfPublicWalls_ShowsTheCurrentPhoto()
    {
        using var f = await PublicAsync();

        var wall = Assert.Single((await new PublicWallList(Reads(f)).PageAsync(0, 20)).Walls);

        Assert.Equal(f.Seeded.Panel, wall.PhotoSha);
    }

    [Fact]
    public async Task TheWallDocument_AndTheLinkPreview_NameTheCurrentPhoto()
    {
        using var f = await PublicAsync();

        var document = await DocumentAsync(f);

        Assert.Equal(f.Seeded.Panel, document.PhotoSha);
        Assert.Contains(f.Seeded.Panel, PublicPageMeta.PhotoUrl(document), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheGuestsWallPage_NamesTheCurrentPhoto()
    {
        using var f = await PublicAsync();
        var reader = new PublicGuestReader(Reads(f), f.Harness.RootContextFactory, VisitorContentWorld.Nobody(), Substitute.For<IKioskContext>());

        Assert.True(await reader.IsGuestAsync(f.Harness.WallId, null));
        var page = await reader.ReadAsync(f.Harness.WallId);

        Assert.Equal(f.Seeded.Panel, page!.PhotoSha);
    }

    [Fact]
    public async Task AGymsWalls_ShowTheCurrentPhoto()
    {
        using var f = await PublicAsync();
        var stranger = await GymKit.AccountAsync(f.Harness, "passer-by");
        var (gymId, _) = await GymKit.GymAsync(f.Harness);
        await GymKit.PutWallIntoAsync(f.Harness, gymId);

        var wall = Assert.Single(await GymKit.ServiceAs(f.Harness, stranger).WallsAsync(gymId));

        Assert.Equal(f.Seeded.Panel, wall.PhotoSha256);
    }

    [Fact]
    public async Task TheDemosCard_ShowsItsCurrentPhoto()
    {
        using var f = await PublicAsync();
        await using (var db = f.Harness.CreateContext())
        {
            var wall = await db.Walls.IgnoreQueryFilters().Include(w => w.Members).SingleAsync(w => w.Id == f.Harness.WallId);
            wall.IsDemo = true;
            db.WallMembers.RemoveRange(wall.Members);
            await db.SaveChangesAsync();
        }

        var settings = new BlocwerkSettings(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Blocwerk:DemoWallId"] = f.Harness.WallId.ToString() }).Build());
        using var guests = new GuestWalls(Reads(f), new PublicWallSet(TimeSpan.Zero), f.Harness.RootContextFactory, settings, NullLogger<GuestWalls>.Instance);

        Assert.Equal(f.Seeded.Panel, (await guests.DemoAsync(default))!.Value.Wall.PhotoSha);
    }

    [Fact]
    public async Task TheWallDocumentOfMembersAndLinks_NamesTheCurrentPhoto()
    {
        using var f = await PublicAsync();
        await using var db = f.Harness.CreateContext();

        Assert.Equal(f.Seeded.Panel, (await WallDocumentBuilder.BuildAsync(db, f.Harness.WallId, default))!.PhotoSha);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(640)]
    public async Task ThePictureRoute_FindsTheCurrentPhotoOnly_InEverySize(int? width)
    {
        using var f = await PublicAsync();
        var (earlier, staged) = await EarlierAndStagedAsync(f);

        Assert.Equal(StatusCodes.Status200OK, (await f.GetAsync(f.Harness.WallId, f.Seeded.Panel, width)).Response.StatusCode);
        foreach (var other in new[] { f.Seeded.WallPhoto, earlier, staged, f.Seeded.ResetPhoto })
        {
            Assert.Equal(StatusCodes.Status404NotFound, (await f.GetAsync(f.Harness.WallId, other, width)).Response.StatusCode);
        }
    }

    [Fact]
    public async Task SomebodySignedInWhoIsNoMember_GetsTheCurrentPhotoOnly()
    {
        using var f = await PublicAsync();
        f.Caller = await GymKit.AccountAsync(f.Harness, "passer-by");

        Assert.Equal(StatusCodes.Status200OK, (await f.GetAsync(f.Harness.WallId, f.Seeded.Panel)).Response.StatusCode);
        Assert.Equal(StatusCodes.Status404NotFound, (await f.GetAsync(f.Harness.WallId, f.Seeded.WallPhoto)).Response.StatusCode);
    }

    [Fact]
    public async Task ACopyKeptByABrowser_IsRefused_OnceThePhotoIsNoLongerTheCurrentOne()
    {
        using var f = await PublicAsync();
        var kept = (await f.GetAsync(f.Harness.WallId, f.Seeded.Panel)).Response;
        Assert.Equal("public, no-cache", kept.Headers.CacheControl.ToString());
        await using (var db = f.Harness.CreateContext())
        {
            (await db.WallPanels.SingleAsync(p => p.Id == f.Seeded.PanelId)).Photo = TestImages.Noise(700, 350, SkiaSharp.SKEncodedImageFormat.Jpeg, 85);
            await db.SaveChangesAsync();
        }

        var again = await f.GetAsync(f.Harness.WallId, f.Seeded.Panel, configure: h => h.Request.Headers.IfNoneMatch = kept.Headers.ETag);

        Assert.Equal(StatusCodes.Status404NotFound, again.Response.StatusCode);
    }

    [Fact]
    public async Task WithoutACentrePanel_TheWallsOwnPhotoStands()
    {
        using var f = await PublicAsync();
        await using (var db = f.Harness.CreateContext())
        {
            await db.WallPanels.Where(p => p.WallId == f.Harness.WallId).ExecuteDeleteAsync();
        }

        Assert.Equal(f.Seeded.WallPhoto, Assert.Single((await new PublicWallList(Reads(f)).PageAsync(0, 20)).Walls).PhotoSha);
        Assert.Equal(f.Seeded.WallPhoto, (await DocumentAsync(f)).PhotoSha);
        var asset = await f.Resolver().ResolveAsync(f.Harness.WallId, f.Seeded.WallPhoto, null, default);
        Assert.NotNull(asset);
        Assert.Equal([1, 2, 3], await f.Resolver().LoadAsync(asset, default));
    }

    private static async Task<AssetRouteFixture> PublicAsync()
    {
        var f = new AssetRouteFixture();
        await f.SeedAsync();
        f.Caller = null;
        await using var db = f.Harness.CreateContext();
        (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == f.Harness.WallId)).IsPublic = true;
        await db.SaveChangesAsync();
        return f;
    }

    private static PublicOnlyDbContextFactory Reads(AssetRouteFixture f) => new(f.Harness.RootContextFactory, PublicWallsSwitch.On);

    private static async Task<WallDocument> DocumentAsync(AssetRouteFixture f)
    {
        await using var db = Reads(f).CreateDbContext();
        return (await PublicDocumentBuilder.WallAsync(db, f.Harness.WallId, default))!;
    }

    // A panel the wall has replaced, and a photo waiting on the live one.
    private static async Task<(string Earlier, string Staged)> EarlierAndStagedAsync(AssetRouteFixture f)
    {
        var (earlier, staged) = (new byte[] { 9, 1 }, new byte[] { 9, 2 });
        await using var db = f.Harness.CreateContext();
        var live = await db.WallPanels.SingleAsync(p => p.Id == f.Seeded.PanelId);
        live.StagedPhoto = staged;
        db.WallPanels.Add(new WallPanel { WallId = f.Harness.WallId, Generation = live.Generation - 1, Photo = earlier, PhotoContentType = "image/jpeg" });
        await db.SaveChangesAsync();
        return (AssetRouteFixture.Hex(earlier), AssetRouteFixture.Hex(staged));
    }
}
