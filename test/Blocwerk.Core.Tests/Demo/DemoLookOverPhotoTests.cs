// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Demo;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// A photo the admin withholds stays out of everything made from it: the 3D view's textures, scene and web mesh go with
/// it, and "the earlier photo" is the one the list showed, never another.
/// </summary>
public sealed class DemoLookOverPhotoTests
{
    [Fact]
    public async Task APanelPhotoLeftOut_TakesTheTexturesSceneAndWebMeshOutOfTheCopy()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        await SeedModelAsync(h);
        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);
        Assert.Equal((1, 1, true), await DerivedAsync(h, made.WallId));

        var sha = (await demos.LookOverAsync(made.WallId, CancellationToken.None)).Items.Single(i => i.Kind == DemoLookOverKind.PanelPhoto).Original;
        await demos.SaveLookOverAsync(made.WallId, [new DemoLookOverEdit(DemoLookOverKind.PanelPhoto, sha, null, DemoPhotoChoice.LeaveOut)], CancellationToken.None);

        Assert.Equal((0, 0, false), await DerivedAsync(h, made.WallId));
    }

    [Fact]
    public async Task TheEarlierPhoto_IsListed_AndTheDemoShowsThatOne_OrNoneOnceItIsReplaced()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);
        var earlier = CaptureScenario.TinyJpeg(7);
        await AddPanelAsync(h, earlier, generation: 0);

        var item = (await demos.LookOverAsync(made.WallId, CancellationToken.None)).Items.Single(i => i.Kind == DemoLookOverKind.PanelPhoto);
        Assert.Equal(ContentHash.ToHex(ContentHash.Of(earlier)), item.EarlierSha);
        Assert.NotNull(await demos.PhotoAsync(made.WallId, item.EarlierSha!, CancellationToken.None));
        await demos.SaveLookOverAsync(made.WallId, [new DemoLookOverEdit(DemoLookOverKind.PanelPhoto, item.Original, null, DemoPhotoChoice.EarlierPhoto)], CancellationToken.None);
        Assert.Equal(ContentHash.Of(DemoPhotos.Clean(earlier)), await DemoPanelShaAsync(h, made.WallId));

        await using (var db = h.CreateContext())
        {
            (await db.WallPanels.SingleAsync(p => p.WallId == h.WallId && p.Generation == 0)).Photo = CaptureScenario.TinyJpeg(9);
            await db.SaveChangesAsync();
        }

        await demos.RefreshAsync(made.WallId, CancellationToken.None);
        Assert.Null(await DemoPanelShaAsync(h, made.WallId));
    }

    [Fact]
    public async Task ANewSourcePhoto_IsLeftOutOnARefresh_UntilTheAdminKeepsIt()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);
        var item = (await demos.LookOverAsync(made.WallId, CancellationToken.None)).Items.Single(i => i.Kind == DemoLookOverKind.PanelPhoto);
        Assert.True(item.New);

        await demos.RefreshAsync(made.WallId, CancellationToken.None);
        Assert.Null(await DemoPanelShaAsync(h, made.WallId));

        await demos.SaveLookOverAsync(made.WallId, [new DemoLookOverEdit(DemoLookOverKind.PanelPhoto, item.Original, null, DemoPhotoChoice.Keep)], CancellationToken.None);
        Assert.NotNull(await DemoPanelShaAsync(h, made.WallId));
        Assert.False((await demos.LookOverAsync(made.WallId, CancellationToken.None)).Items.Single(i => i.Kind == DemoLookOverKind.PanelPhoto).New);
    }

    [Fact]
    public async Task TheEarlierPhoto_IsRefused_WhereTheListShowsNone()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);
        var item = (await demos.LookOverAsync(made.WallId, CancellationToken.None)).Items.Single(i => i.Kind == DemoLookOverKind.PanelPhoto);

        Assert.Null(item.EarlierSha);
        await Assert.ThrowsAsync<UserFacingException>(() => demos.SaveLookOverAsync(
            made.WallId, [new DemoLookOverEdit(DemoLookOverKind.PanelPhoto, item.Original, null, DemoPhotoChoice.EarlierPhoto)], CancellationToken.None));
    }

    [Fact]
    public async Task TheDemosOwnPhoto_IsItsCentrePanels_OrNone_AndTheTexturesNeedNoOtherAnswer()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        await SeedModelAsync(h);
        await using (var db = h.CreateContext())
        {
            (await db.Walls.SingleAsync(w => w.Id == h.WallId)).Photo = CaptureScenario.TinyJpeg(5);
            await db.SaveChangesAsync();
        }

        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);
        var photo = Assert.Single(
            (await demos.LookOverAsync(made.WallId, CancellationToken.None)).Items, i => DemoLookOverRules.IsPhoto(i.Kind));
        Assert.Equal(DemoLookOverKind.PanelPhoto, photo.Kind);

        await demos.SaveLookOverAsync(made.WallId, [new DemoLookOverEdit(photo.Kind, photo.Original, null, DemoPhotoChoice.Keep)], CancellationToken.None);
        Assert.NotNull(await DemoPanelShaAsync(h, made.WallId));
        Assert.Equal(await DemoPanelShaAsync(h, made.WallId), await DemoCoverShaAsync(h, made.WallId));
        Assert.Equal((1, 1, true), await DerivedAsync(h, made.WallId));

        await demos.SaveLookOverAsync(made.WallId, [new DemoLookOverEdit(photo.Kind, photo.Original, null, DemoPhotoChoice.LeaveOut)], CancellationToken.None);
        Assert.Null(await DemoCoverShaAsync(h, made.WallId));
    }

    [Fact]
    public async Task AnEarlierAnswerToLeaveTheWallPhotoOut_StaysInForce_UntilTheAdminKeepsIt()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        await SeedModelAsync(h);
        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);
        var panel = (await demos.LookOverAsync(made.WallId, CancellationToken.None)).Items.Single(i => i.Kind == DemoLookOverKind.PanelPhoto);
        await demos.SaveLookOverAsync(made.WallId, [new DemoLookOverEdit(panel.Kind, panel.Original, null, DemoPhotoChoice.Keep)], CancellationToken.None);
        await using (var db = h.CreateContext())
        {
            var source = await db.Walls.SingleAsync(w => w.Id == h.WallId);
            source.Photo = CaptureScenario.TinyJpeg(5);
            db.DemoLookOverChoices.Add(new DemoLookOverChoice
            {
                DemoWallId = made.WallId,
                Kind = DemoLookOverKind.WallPhoto,
                Original = ContentHash.ToHex(ContentHash.Of(source.Photo))!,
                Photo = DemoPhotoChoice.LeaveOut,
            });
            await db.SaveChangesAsync();
        }

        await demos.RefreshAsync(made.WallId, CancellationToken.None);
        Assert.Equal((0, 0, false), await DerivedAsync(h, made.WallId));

        var asked = (await demos.LookOverAsync(made.WallId, CancellationToken.None)).Items.Single(i => i.Kind == DemoLookOverKind.WallPhoto);
        Assert.NotNull(await demos.PhotoAsync(made.WallId, asked.Original, CancellationToken.None));
        await demos.SaveLookOverAsync(made.WallId, [new DemoLookOverEdit(asked.Kind, asked.Original, null, DemoPhotoChoice.Keep)], CancellationToken.None);

        Assert.Equal((1, 1, true), await DerivedAsync(h, made.WallId));
        Assert.DoesNotContain((await demos.LookOverAsync(made.WallId, CancellationToken.None)).Items, i => i.Kind == DemoLookOverKind.WallPhoto);
    }

    [Fact]
    public async Task ASourceWithoutALivePanelPhoto_GivesTheDemoNoTextures()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        await SeedModelAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Holds.ExecuteUpdateAsync(s => s.SetProperty(x => x.WallPanelId, (Guid?)null));
            await db.WallPanels.ExecuteDeleteAsync();
        }

        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);
        Assert.Equal((0, 0, false), await DerivedAsync(h, made.WallId));
        await demos.RefreshAsync(made.WallId, CancellationToken.None);
        Assert.Equal((0, 0, false), await DerivedAsync(h, made.WallId));
    }

    private static async Task SeedModelAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var model = new WallGeometryModel { WallId = h.WallId, Json = "{\"facets\":[]}", Source = "scan", IsActive = true };
        db.WallGeometryModels.Add(model);
        db.WallGeometryTextures.Add(new WallGeometryTexture { GeometryModelId = model.Id, FacetId = "0", StoredPath = "facet-0.jpg" });
        db.WallGeometrySplats.Add(new WallGeometrySplat { GeometryModelId = model.Id, StoredPath = "scene.spz", FrameJson = "{}" });
        await db.SaveChangesAsync();
    }

    /// <summary>The demo's textures and scenes, and whether its model names a web mesh other than its own.</summary>
    private static async Task<(int Textures, int Splats, bool WebMesh)> DerivedAsync(WallTestHarness h, Guid demoId)
    {
        await using var db = h.CreateContext();
        var model = await db.WallGeometryModels.SingleAsync(m => m.WallId == demoId);
        return (
            await db.WallGeometryTextures.CountAsync(t => t.GeometryModelId == model.Id),
            await db.WallGeometrySplats.CountAsync(s => s.GeometryModelId == model.Id),
            model.ScanMeshModelId is not null);
    }

    private static async Task<byte[]?> DemoPanelShaAsync(WallTestHarness h, Guid demoId)
    {
        await using var db = h.CreateContext();
        return (await db.WallPanels.SingleAsync(p => p.WallId == demoId)).PhotoSha256;
    }

    private static async Task<byte[]?> DemoCoverShaAsync(WallTestHarness h, Guid demoId)
    {
        await using var db = h.CreateContext();
        return (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == demoId)).PhotoSha256;
    }

    private static async Task AddPanelAsync(WallTestHarness h, byte[] photo, int generation)
    {
        await using var db = h.CreateContext();
        db.WallPanels.Add(new WallPanel { WallId = h.WallId, Col = 0, Row = 0, Photo = photo, PhotoContentType = "image/jpeg", Generation = generation });
        await db.SaveChangesAsync();
    }
}
