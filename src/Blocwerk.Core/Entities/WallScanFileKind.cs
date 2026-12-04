// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>What a <see cref="WallScanFile"/> holds.</summary>
public enum WallScanFileKind
{
    /// <summary>A zoom tile (WebP) of a <see cref="WallScanZoom"/>.</summary>
    Tile,

    /// <summary>A piece of a <see cref="WallScanMesh"/> (the BWM1 format).</summary>
    MeshChunk,

    /// <summary>The texture (JPEG) of a <see cref="WallScanMesh"/>.</summary>
    MeshTexture,
}
