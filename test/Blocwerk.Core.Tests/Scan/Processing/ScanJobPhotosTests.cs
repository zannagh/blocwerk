// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>Which photos go into a scan job: the ones the dialog chose, each a photo of the package with one panel.</summary>
public class ScanJobPhotosTests
{
    private static readonly ScanManifest Manifest = ScanPhotoPackage.Build(Guid.NewGuid()).Manifest;

    [Fact]
    public void WithoutAChoice_TheManifestsPlacedPhotosAreTaken()
    {
        Assert.Equal([new ScanJobPhoto(ScanPhotoPackage.Placed, "p01", 1, -2)], ScanJobPhotos.Choose(Manifest, null));
        Assert.Equal(
            [new ScanPanelPhoto(ScanPhotoPackage.Placed, 1, -2), new ScanPanelPhoto(ScanPhotoPackage.Unplaced, null, null)],
            ScanJobPhotos.Offered(Manifest));
    }

    [Fact]
    public void AChoice_SetsAPanelForAPhotoTheAppDidNotPlace_AndMatchesNamesWithoutCase()
    {
        var chosen = ScanJobPhotos.Choose(Manifest, [new ScanPanelPhoto("PHOTOS/P02.JPG", 0, 0), new ScanPanelPhoto(ScanPhotoPackage.Placed, 2, 0)]);

        Assert.Equal([new ScanJobPhoto(ScanPhotoPackage.Unplaced, "p02", 0, 0), new ScanJobPhoto(ScanPhotoPackage.Placed, "p01", 2, 0)], chosen);
    }

    [Theory]
    [InlineData("photos/p02.jpg", null, 0, "Give photos/p02.jpg a panel")]
    [InlineData("photos/p02.jpg", 101, 0, "Give photos/p02.jpg a panel")]
    [InlineData("photos/p09.jpg", 0, 0, "photos/p09.jpg is not a photo of this scan.")]
    [InlineData("video/seg0-000.mov", 0, 0, "video/seg0-000.mov is not a photo of this scan.")]
    [InlineData("photos/p02.jpg", 1, -2, "Two photos are set to the same panel (1, -2).")]
    public void ABadChoice_IsRefused(string file, int? col, int row, string message)
    {
        var refused = Assert.Throws<ScanUploadException>(
            () => ScanJobPhotos.Choose(Manifest, [new ScanPanelPhoto(ScanPhotoPackage.Placed, 1, -2), new ScanPanelPhoto(file, col, row)]));

        Assert.Equal(ScanUploadException.BadRequest, refused.StatusCode);
        Assert.StartsWith(message, refused.Message);
    }

    [Fact]
    public void NoPhoto_IsRefused()
    {
        var refused = Assert.Throws<ScanUploadException>(() => ScanJobPhotos.Choose(Manifest, []));

        Assert.Equal("Choose at least one photo and its panel.", refused.Message);
    }
}
