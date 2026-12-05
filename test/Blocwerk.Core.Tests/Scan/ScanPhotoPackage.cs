// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary><see cref="ScanPackageBuilder"/>'s package with two photos: one on panel (1, -2), one whose panel is not known yet.</summary>
internal static class ScanPhotoPackage
{
    public const string Placed = "photos/p01.heic";

    public const string Unplaced = "photos/p02.jpg";

    public static (ScanManifest Manifest, Dictionary<string, byte[]> Files) Build(Guid wallId)
    {
        var (manifest, files) = ScanPackageBuilder.Build(wallId);
        files[Placed] = [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70, 0x68, 0x65, 0x69, 0x63];
        files[Unplaced] = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];
        return (manifest with
        {
            Files = [.. manifest.Files!, ScanRawPackage.Entry(Placed, files[Placed]), ScanRawPackage.Entry(Unplaced, files[Unplaced])],
            PanelPhotos = [new ScanPanelPhoto(Placed, 1, -2), new ScanPanelPhoto(Unplaced, null, null)],
        }, files);
    }
}
