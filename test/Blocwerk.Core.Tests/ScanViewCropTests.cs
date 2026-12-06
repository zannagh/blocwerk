// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Services.PanelCrop;
using Blocwerk.Core.Services.ScanView;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A crop in the wall editor keeps the scan zoom: the zoom made for the uncropped photo is served for the crop, with the
/// crop rectangle so the tiles and the magnifier are read through it, after a second crop too; undo shows it plainly.
/// </summary>
public sealed class ScanViewCropTests : IDisposable
{
    private static readonly byte[] TileBytes = [41, 41, 41];
    private static readonly PanelCropRect First = new(0.1, 0.1, 0.9, 0.8);
    private static readonly PanelCropRect Second = new(0.25, 0.125, 0.5, 0.75);

    private readonly PanelCropFixture f = new();

    public void Dispose() => f.Dispose();

    [Fact]
    public async Task ACroppedPanel_KeepsItsZoom_ReadThroughTheCrop()
    {
        await SeedZoomAsync();

        await f.Service.CropAsync(f.Harness.WallId, f.PanelId, First, confirmRemovals: true);

        var panel = await ZoomedPanelAsync();
        Assert.Equal(ContentHash.ToHex(ContentHash.Of(f.OriginalPhoto)), panel.PhotoSha);
        Assert.Equal(PanelCropFixture.PhotoWidth, panel.Width);
        AssertCrop(await StoredCropAsync(), panel.Crop);
        Assert.Equal(0.1, panel.Crop![0], 2);
        Assert.Equal(0.9, panel.Crop[2], 2);
        Assert.NotNull(await TileAsync());
    }

    [Fact]
    public async Task ASecondCrop_MovesTheRectangle_AndKeepsTheZoom()
    {
        await SeedZoomAsync();
        await f.Service.CropAsync(f.Harness.WallId, f.PanelId, First, confirmRemovals: true);
        var first = (await ZoomedPanelAsync()).Crop!;

        await f.Service.CropAsync(f.Harness.WallId, f.PanelId, Second, confirmRemovals: true);

        var second = (await ZoomedPanelAsync()).Crop!;
        AssertCrop(await StoredCropAsync(), second);
        Assert.Equal(first[0] + (Second.Left * first[2]), second[0], 2);
        Assert.Equal(first[2] * Second.Width, second[2], 2);
        Assert.NotNull(await TileAsync());
    }

    [Fact]
    public async Task UndoingTheCrop_ShowsTheZoomOnTheWholePhotoAgain()
    {
        await SeedZoomAsync();
        await f.Service.CropAsync(f.Harness.WallId, f.PanelId, First, confirmRemovals: true);
        await f.Service.CropAsync(f.Harness.WallId, f.PanelId, Second, confirmRemovals: true);

        await f.Service.UndoAsync(f.Harness.WallId, f.PanelId);

        var panel = await ZoomedPanelAsync();
        Assert.Null(panel.Crop);
        Assert.NotNull(await TileAsync());
    }

    [Fact]
    public async Task AZoomOfAnotherPhoto_StaysOff_AfterACrop()
    {
        await SeedZoomAsync(ContentHash.Of([1, 2, 3])!);

        await f.Service.CropAsync(f.Harness.WallId, f.PanelId, First, confirmRemovals: true);

        Assert.Null(await Service().GetAsync(f.Harness.WallId));
        Assert.Null(await TileAsync());
    }

    private static void AssertCrop(WallPanelCrop stored, double[]? served)
    {
        Assert.NotNull(served);
        Assert.Equal(new[] { stored.Left, stored.Top, stored.Width, stored.Height }, served);
    }

    private ScanViewService Service() => new(f.Harness.DbContextFactory, f.Harness.CurrentUser);

    private async Task<ScanViewPanel> ZoomedPanelAsync() =>
        Assert.Single((await Service().GetAsync(f.Harness.WallId))!.Panels, p => p.PanelId == f.PanelId);

    private async Task<WallPanelCrop> StoredCropAsync()
    {
        await using var db = f.Harness.CreateContext();
        return await db.WallPanelCrops.AsNoTracking().SingleAsync(c => c.WallPanelId == f.PanelId);
    }

    private async Task<ResolvedAsset?> TileAsync()
    {
        await using var db = f.Harness.CreateContext();
        var files = Substitute.For<ICaptureFileStore>();
        files.ResolvePhysicalPath(Arg.Any<string>()).Returns("/tile.webp");
        return await AssetFileLookups.ScanFileAsync(db, files, f.Harness.WallId, ContentHash.Of(TileBytes)!, default);
    }

    private async Task SeedZoomAsync(byte[]? photoSha = null)
    {
        await f.SeedAsync();
        await using var db = f.Harness.CreateContext();
        var zoom = new WallScanZoom
        {
            PanelId = f.PanelId, PhotoSha256 = photoSha ?? ContentHash.Of(f.OriginalPhoto)!,
            Width = PanelCropFixture.PhotoWidth, Height = PanelCropFixture.PhotoHeight, TileSize = 256, FadeFrom = 1.5, FadeTo = 3,
        };
        db.WallScanZooms.Add(zoom);
        db.WallScanFiles.Add(new WallScanFile
        {
            Kind = WallScanFileKind.Tile, ZoomId = zoom.Id, Level = 1, ContentType = "image/webp", StoredPath = "tile.webp",
            SizeBytes = TileBytes.Length, Sha256 = ContentHash.Of(TileBytes),
        });
        await db.SaveChangesAsync();
    }
}
