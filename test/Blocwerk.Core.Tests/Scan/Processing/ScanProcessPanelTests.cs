// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>A start is refused before any job when the photos do not fit the wall's panels.</summary>
public class ScanProcessPanelTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task APhotoOnAPanelTheWallDoesNotHave_OrAPanelWithoutAPhoto_IsRefusedBeforeAnyJob()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);

        var stray = await Assert.ThrowsAsync<ScanUploadException>(
            () => s.Service.StartAsync(s.Wall.WallId, s.ScanId, [new ScanPanelPhoto(ScanImportScenario.Photo, 1, 0)], None));
        await using (var db = h.CreateContext())
        {
            db.WallPanels.Add(new WallPanel { WallId = s.Wall.WallId, Col = 1, Row = 0, Photo = [1], PhotoContentType = "image/jpeg", Generation = 2 });
            await db.SaveChangesAsync();
        }

        var uncovered = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None));

        Assert.Equal("Panel (1, 0) of photos/IMG_A.heic is not one of the wall's panels; choose an existing panel.", stray.Message);
        Assert.Equal("No photo is chosen for the wall's panel (1, 0); every panel needs one, or it would keep holds from before.", uncovered.Message);
        Assert.Equal(WallCaptureStatus.Received, (await s.CaptureAsync()).Status);
    }
}
