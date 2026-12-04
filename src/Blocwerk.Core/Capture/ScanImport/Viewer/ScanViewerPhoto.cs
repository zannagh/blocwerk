// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.ScanView;

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>One photo of the <see cref="ScanViewerManifest"/>.</summary>
/// <param name="Name">The photo's name, which is its folder under <c>tiles/</c>.</param>
/// <param name="Col">The panel's column on the wall.</param>
/// <param name="Row">The panel's row on the wall.</param>
/// <param name="PhotoSha256">SHA-256 (lowercase hex) of the panel photo the tiles belong to.</param>
/// <param name="Width">Photo width, px.</param>
/// <param name="Height">Photo height, px.</param>
/// <param name="Camera">The photo's camera, wall-model mm; null when unknown.</param>
/// <param name="Tile">A full tile's side, px.</param>
/// <param name="Fade">Zoom at which the tiles start to show and at which they show fully.</param>
/// <param name="Levels">Per level, its tiles (<c>col_row</c>).</param>
public sealed record ScanViewerPhoto(
    string Name,
    int? Col,
    int? Row,
    string PhotoSha256,
    int Width,
    int Height,
    ScanViewCamera? Camera,
    int Tile,
    double[] Fade,
    IReadOnlyDictionary<string, string[]> Levels);
