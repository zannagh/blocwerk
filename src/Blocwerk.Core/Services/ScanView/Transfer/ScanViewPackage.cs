// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <summary>
/// The manifest (<c>scan-view.json</c>) of a wall's scan view package: the zoom of every live panel photo and the live
/// mesh, with their files under <c>files/</c> of the zip. Made on the instance the scan update ran on, imported onto one
/// that has received the same panels through the journal replay (same ids, same photo bytes).
/// </summary>
/// <param name="Version">The package format; 1.</param>
/// <param name="WallId">The wall.</param>
/// <param name="Zooms">The zooms.</param>
/// <param name="Mesh">The live mesh, or null.</param>
public sealed record ScanViewPackage(int Version, Guid WallId, IReadOnlyList<ScanViewPackageZoom> Zooms, ScanViewPackageMesh? Mesh)
{
    /// <summary>The format written and read.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The manifest's entry name.</summary>
    public const string ManifestEntry = "scan-view.json";
}
