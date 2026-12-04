// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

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
public sealed record ScanViewPanel(
    Guid PanelId,
    string PhotoSha,
    int Width,
    int Height,
    int Tile,
    double[] Fade,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Levels,
    ScanViewCamera? Camera);
