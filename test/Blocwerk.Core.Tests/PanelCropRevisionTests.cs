// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Core.Services.PanelCrop;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A crop names the photo revision it was drawn on, and the crop's own write checks it.</summary>
public class PanelCropRevisionTests
{
    private static readonly PanelCropRect Rect = new(0.1, 0.1, 0.8, 0.8);

    [Fact]
    public async Task ACropDrawnOnAnOlderPhoto_IsRefused_AndWritesNothing()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await f.Service.CropAsync(f.Harness.WallId, f.PanelId, Rect, confirmRemovals: true, expectedPhotoRevision: 0);
        var cropped = await f.LoadPanelAsync();

        var refused = await Assert.ThrowsAsync<UserFacingException>(
            () => f.Service.CropAsync(f.Harness.WallId, f.PanelId, Rect, confirmRemovals: true, expectedPhotoRevision: 0));

        Assert.Equal(IPanelCropService.StaleRevision, refused.Message);
        var after = await f.LoadPanelAsync();
        Assert.Equal(cropped.PhotoRevision, after.PhotoRevision);
        Assert.Equal(cropped.Photo, after.Photo);
    }

    [Fact]
    public async Task TwoCropsOfTheSamePhotoAtOnce_OnlyOneLands()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();

        var crops = Enumerable.Range(0, 2)
            .Select(_ => Task.Run(() => f.Service.CropAsync(f.Harness.WallId, f.PanelId, Rect, confirmRemovals: true, expectedPhotoRevision: 0)))
            .ToList();
        await Task.WhenAll(crops.Select(c => c.ContinueWith(_ => { }, TaskScheduler.Default)));

        Assert.Single(crops, c => c.IsCompletedSuccessfully);
        var lost = Assert.Single(crops, c => c.IsFaulted);
        Assert.Equal(IPanelCropService.StaleRevision, lost.Exception!.InnerException!.Message);
        Assert.Equal(1, (await f.LoadPanelAsync()).PhotoRevision);
    }

    [Fact]
    public async Task ANewPhotoUploadedBetweenTheCropsCheckAndItsSave_IsNotOverwrittenByTheCrop()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        Task upload = Task.CompletedTask;
        var racing = new RaceBeforeTransactionFactory(f.Harness.DbContextFactory.ConnectionString, _ =>
        {
            // The re-upload arrives after the crop checked revision 0; it gets a second to land before the crop saves.
            upload = Task.Run(() => f.Harness.WallService.UploadPhotoAsync(
                f.Harness.WallId, PanelCropFixture.Jpeg(200, 150), "image/jpeg", autoDetect: false));
            Task.WhenAny(upload, Task.Delay(TimeSpan.FromSeconds(1))).Wait();
        });
        var crops = new PanelCropService(racing, f.Harness.CurrentUser, NullLogger<PanelCropService>.Instance);

        await crops.CropAsync(f.Harness.WallId, f.PanelId, Rect, confirmRemovals: true, expectedPhotoRevision: 0);
        await upload;

        var panel = await f.LoadPanelAsync();
        await using var db = f.Harness.CreateContext();
        var wallPhoto = await db.Walls.Where(w => w.Id == f.Harness.WallId).Select(w => w.Photo).SingleAsync();
        Assert.Equal(wallPhoto, panel.Photo);
        Assert.Equal(2, panel.PhotoRevision);
        Assert.False(await db.WallPanelCrops.AnyAsync(c => c.WallPanelId == f.PanelId));
    }
}
