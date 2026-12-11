// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Contracts.Assets;

/// <summary>The kinds of <see cref="ManifestAsset.Kind"/>.</summary>
public static class ManifestAssetKinds
{
    public const string Panel = "panel";
    public const string WallPhoto = "wallPhoto";
    public const string ResetPhoto = "resetPhoto";
    public const string Gallery = "gallery";
    public const string Texture = "texture";
    public const string Mask = "mask";
    public const string Splat = "splat";

    /// <summary>A piece of the wall's scan mesh. Listed for members only, never for read-only guests.</summary>
    public const string MeshChunk = "meshChunk";

    /// <summary>The scan mesh's one texture, listed with its pieces.</summary>
    public const string MeshTexture = "meshTexture";
    public const string VideoThumbnail = "videoThumb";
}
