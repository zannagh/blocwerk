// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Assets.Resolution;

/// <summary>
/// Which asset kinds the public audience may be served, in one place: only what the public documents list. A kind added
/// to <see cref="AssetKind"/> is refused to the public until it is decided here (a test fails on an unlisted kind).
/// </summary>
public static class PublicAssetKinds
{
    /// <summary>True when the public documents list assets of <paramref name="kind"/>.</summary>
    /// <param name="kind">The asset kind.</param>
    /// <returns>True for live panel photos and the wall photo.</returns>
    public static bool Lists(AssetKind kind) => kind switch
    {
        AssetKind.Panel or AssetKind.WallPhoto => true,

        // No public document lists the 3D files yet (3D for visitors comes later), so they are not served either.
        AssetKind.Texture or AssetKind.Mask or AssetKind.Splat => false,
        AssetKind.ResetPhoto or AssetKind.Gallery or AssetKind.ScanFile or AssetKind.VideoThumbnail => false,
        _ => false,
    };
}
