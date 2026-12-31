// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Services.ScanView;

/// <summary>The scan imagery of one live panel photo.</summary>
/// <param name="PanelId">The panel.</param>
/// <param name="PhotoSha">The photo the tiles belong to.</param>
/// <param name="Width">Photo width, px.</param>
/// <param name="Height">Photo height, px.</param>
/// <param name="Tile">A full tile's side, px.</param>
/// <param name="Fade">Zoom at which the tiles start to show and at which they show fully.</param>
/// <param name="Levels">Per level, each tile (<c>col_row</c>) and its file, read through <c>/a/{sha}</c>.</param>
/// <param name="Camera">The photo's camera; null when the mesh it belongs to is not the one shown.</param>
/// <param name="Crop">
/// Where the panel's photo lies in the photo the tiles belong to, as shares <c>[left, top, width, height]</c>, when the
/// panel shows a crop of it; null when it shows that photo itself.
/// </param>
/// <param name="ShownPhotoSha">The photo the panel shows: <paramref name="PhotoSha"/>'s photo, or the crop of it. Read by
/// the website only, so not part of the app API.</param>
public sealed record ScanViewPanel(
    Guid PanelId,
    string PhotoSha,
    int Width,
    int Height,
    int Tile,
    double[] Fade,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Levels,
    ScanViewCamera? Camera,
    double[]? Crop = null,
    [property: JsonIgnore] string? ShownPhotoSha = null);
