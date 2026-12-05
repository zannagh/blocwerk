// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <summary>A <see cref="Entities.WallScanZoom"/> in a <see cref="ScanViewPackage"/>.</summary>
/// <param name="Id">The row's id (kept on import).</param>
/// <param name="PanelId">The panel.</param>
/// <param name="PhotoSha256">The photo's hash (hex) the tiles were made for.</param>
/// <param name="GeometryModelId">The model of its camera, or null.</param>
/// <param name="Width">The photo's width.</param>
/// <param name="Height">The photo's height.</param>
/// <param name="TileSize">A tile's side.</param>
/// <param name="FadeFrom">Where the tiles start to show.</param>
/// <param name="FadeTo">Where they show fully.</param>
/// <param name="CameraJson">The camera, or null.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="Files">Its tiles.</param>
public sealed record ScanViewPackageZoom(
    Guid Id,
    Guid PanelId,
    string PhotoSha256,
    Guid? GeometryModelId,
    int Width,
    int Height,
    int TileSize,
    double FadeFrom,
    double FadeTo,
    string? CameraJson,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ScanViewPackageFile> Files);
