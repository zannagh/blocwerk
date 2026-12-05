// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>
/// The photos taken with a scan: <c>photos/</c> files listed in <c>files</c>, each named once by the optional
/// <c>panelPhotos</c>, with a whole panel or none, at most 20, each at most 30 MiB.
/// </summary>
public class ScanManifestPhotosTests
{
    private static readonly Guid WallId = Guid.NewGuid();

    [Theory]
    [InlineData("photos/p01.heic", true)]
    [InlineData("photos/IMG_5230.jpg", true)]
    [InlineData("photos/p01.jpeg", true)]
    [InlineData("photos/IMG_5230.HEIC", true)]
    [InlineData("photos/IMG_5231.JPG", true)]
    [InlineData("photos/p01.Jpeg", true)]
    [InlineData("photos/p01.png", false)]
    [InlineData("video/seg0-000.MOV", false)]
    [InlineData("raw/imu-gyro.CSV", false)]
    [InlineData("raw/imu-gyro.PART", false)]
    [InlineData("photos/sub/p01.heic", false)]
    [InlineData("photos/../p01.heic", false)]
    public void APhotoName_IsAHeicOrJpegInPhotos(string name, bool valid)
    {
        Assert.Equal(valid ? ScanFileKind.Photo : ScanFileKind.Invalid, ScanFileNames.KindOf(name));
    }

    [Fact]
    public void Photos_WithAndWithoutAPanel_AreValid_AndAPackageWithoutPhotosStaysValid()
    {
        var (manifest, _) = ScanPhotoPackage.Build(WallId);

        Assert.Empty(ScanManifestValidator.Validate(manifest, WallId));
        Assert.Empty(ScanManifestValidator.Validate(ScanPackageBuilder.Build(WallId).Manifest with { PanelPhotos = [] }, WallId));
    }

    [Fact]
    public void ThePanelPhotos_AreReadFromTheJson()
    {
        var read = JsonSerializer.Deserialize<ScanManifest>(
            """{"panelPhotos":[{"file":"photos/p01.heic","col":1,"row":-2},{"file":"photos/p02.jpg"}]}""", CapturePackageFiles.Json)!;

        Assert.Equal([new ScanPanelPhoto("photos/p01.heic", 1, -2), new ScanPanelPhoto("photos/p02.jpg", null, null)], read.PanelPhotos);
    }

    [Fact]
    public void AListedPhoto_ThatPanelPhotosDoesNotName_IsRefused()
    {
        var (manifest, _) = ScanPhotoPackage.Build(WallId);

        var problems = ScanManifestValidator.Validate(manifest with { PanelPhotos = [manifest.PanelPhotos![0]] }, WallId);

        Assert.Contains($"files lists {ScanPhotoPackage.Unplaced}, but nothing in the manifest uses it.", problems);
    }

    [Fact]
    public void ANamedPhoto_ThatFilesDoesNotList_IsRefused()
    {
        var (manifest, _) = ScanPhotoPackage.Build(WallId);

        var problems = ScanManifestValidator.Validate(manifest with { PanelPhotos = [.. manifest.PanelPhotos!, new("photos/p03.heic", 0, 0)] }, WallId);

        Assert.Contains("panelPhotos names photos/p03.heic, which files does not list.", problems);
    }

    [Theory]
    [InlineData("photos/p01.heic", 1, null, "needs both col and row")]
    [InlineData("photos/p01.heic", null, 0, "needs both col and row")]
    [InlineData("photos/p01.heic", 101, 0, "more than 100 panels")]
    [InlineData("photos/p01.heic", 0, -101, "more than 100 panels")]
    [InlineData("video/seg0-000.mov", 0, 0, "is not a photo file name")]
    [InlineData(null, 0, 0, "is not a photo file name")]
    public void ABadPanelPhoto_IsRefusedByName(string? file, int? col, int? row, string expected)
    {
        var (manifest, _) = ScanPhotoPackage.Build(WallId);

        var problems = ScanManifestValidator.Validate(manifest with { PanelPhotos = [new(file, col, row), manifest.PanelPhotos![1]] }, WallId);

        Assert.Contains(problems, p => p.StartsWith("panelPhotos", StringComparison.Ordinal) && p.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void APhotoNamedTwice_IsRefused()
    {
        var (manifest, _) = ScanPhotoPackage.Build(WallId);

        var problems = ScanManifestValidator.Validate(manifest with { PanelPhotos = [.. manifest.PanelPhotos!, manifest.PanelPhotos![0]] }, WallId);

        Assert.Contains($"panelPhotos names {ScanPhotoPackage.Placed} twice.", problems);
    }

    [Fact]
    public void TwoPhotosOnOnePanel_AreRefused_TwoWithoutAPanelAreNot()
    {
        var (manifest, _) = ScanPhotoPackage.Build(WallId);
        var placed = manifest.PanelPhotos![0];

        var twice = ScanManifestValidator.Validate(manifest with { PanelPhotos = [placed, new(ScanPhotoPackage.Unplaced, placed.Col, placed.Row)] }, WallId);
        var open = ScanManifestValidator.Validate(manifest with { PanelPhotos = [placed with { Col = null, Row = null }, manifest.PanelPhotos![1]] }, WallId);

        Assert.Contains($"panelPhotos: {ScanPhotoPackage.Unplaced} and {ScanPhotoPackage.Placed} are both on panel (1, -2); one photo per panel.", twice);
        Assert.Empty(open);
    }

    [Fact]
    public void APhotoNamedTwiceInAnotherCase_IsRefused()
    {
        var (manifest, _) = ScanPhotoPackage.Build(WallId);
        var upper = ScanPhotoPackage.Placed.ToUpperInvariant().Replace("PHOTOS/", "photos/", StringComparison.Ordinal);

        var problems = ScanManifestValidator.Validate(
            manifest with
            {
                Files = [.. manifest.Files!, new ScanFileEntry(upper, 12, new string('a', 64))],
                PanelPhotos = [.. manifest.PanelPhotos!, new(upper, null, null)],
            },
            WallId);

        Assert.Contains($"panelPhotos names {upper} twice.", problems);
    }

    [Fact]
    public void MoreThanTwentyPhotos_AreRefused_TwentyAreNot()
    {
        var (manifest, _) = ScanPackageBuilder.Build(WallId);

        Assert.Empty(ScanManifestValidator.Validate(WithPhotos(manifest, 20), WallId));
        Assert.Contains("A package may hold at most 20 photos.", ScanManifestValidator.Validate(WithPhotos(manifest, 21), WallId));
    }

    [Fact]
    public void APhotoOverThirtyMegabytes_IsRefused()
    {
        var (manifest, _) = ScanPhotoPackage.Build(WallId);

        Assert.Empty(ScanManifestValidator.Validate(WithPlacedBytes(manifest, ScanPackageLimits.MaxPhotoFileBytes), WallId));
        Assert.Contains(
            ScanManifestValidator.Validate(WithPlacedBytes(manifest, ScanPackageLimits.MaxPhotoFileBytes + 1), WallId),
            p => p.StartsWith($"{ScanPhotoPackage.Placed}: bytes", StringComparison.Ordinal));
    }

    private static ScanManifest WithPlacedBytes(ScanManifest manifest, long bytes) =>
        manifest with { Files = manifest.Files!.Select(f => f.Name == ScanPhotoPackage.Placed ? f with { Bytes = bytes } : f).ToList() };

    private static ScanManifest WithPhotos(ScanManifest manifest, int count)
    {
        var names = Enumerable.Range(1, count).Select(i => $"photos/p{i:D2}.heic").ToList();
        return manifest with
        {
            Files = [.. manifest.Files!, .. names.Select(n => new ScanFileEntry(n, 1000, new string('a', 64)))],
            PanelPhotos = names.Select((n, i) => new ScanPanelPhoto(n, i, 0)).ToList(),
        };
    }
}
