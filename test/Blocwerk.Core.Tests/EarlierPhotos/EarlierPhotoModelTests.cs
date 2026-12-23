// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.EarlierPhotos;

/// <summary>
/// The removed photo was one of the uploads the active 3D model was made from: that upload goes, the capture's others stay,
/// and the 3D view opens as before.
/// </summary>
public class EarlierPhotoModelTests
{
    [Fact]
    public async Task TheActiveModel_StillOpens_WithOneUploadLess()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        s.SplatClient.IsConfigured = true;
        await s.Processor.ProcessAsync(await s.StartCaptureAsync(photos: 3), CancellationToken.None);
        var old = new WallPanel { WallId = h.WallId, Generation = 1, PhotoContentType = "image/jpeg" };
        string upload;
        await using (var db = h.CreateContext())
        {
            upload = (await db.WallCapturePhotos.OrderBy(p => p.Index).FirstAsync()).StoredPath;
            old.Photo = await s.Files.ReadAsync(upload, default);
            db.WallPanels.AddRange(
                old, new WallPanel { WallId = h.WallId, Generation = 2, Photo = TestImages.Noise(80, 60), PhotoContentType = "image/jpeg" });
            await db.SaveChangesAsync();
        }

        var before = await ViewAsync(h);
        var service = new EarlierPhotoService(
            h.DbContextFactory, h.CurrentUser, s.Files, new RemovedPhotoFiles(h.RootContextFactory, Substitute.For<IImageVariantEraser>()),
            new GalleryCopies(Substitute.For<IWallImageStorage>()),
            NullLogger<EarlierPhotoService>.Instance);

        await service.RemoveAsync(h.WallId, EarlierPhotoKind.Panel, old.Id);

        Assert.Null(await s.Files.ReadAsync(upload, default));
        await using var check = h.CreateContext();
        Assert.Equal([2, 3], await check.WallCapturePhotos.OrderBy(p => p.Index).Select(p => p.Index).ToListAsync());
        Assert.True((await check.WallGeometryModels.SingleAsync()).IsActive);
        var after = await ViewAsync(h);
        Assert.Equal(before.SplatUrl, after.SplatUrl);
        Assert.Equal(before.Textures.Count, after.Textures.Count);
        Assert.NotEmpty(after.Textures);
    }

    private static async Task<Wall3DView> ViewAsync(WallTestHarness h)
    {
        var service = new Wall3DViewService(
            h.WallService, h.CurrentUser, h.DbContextFactory, Wall3DViewAccessTests.Captures(h), NullLogger<Wall3DViewService>.Instance);
        var result = await service.BuildAsync(h.WallId, null);
        Assert.Equal(Wall3DViewStatus.Ok, result.Status);
        return result.View!;
    }
}
