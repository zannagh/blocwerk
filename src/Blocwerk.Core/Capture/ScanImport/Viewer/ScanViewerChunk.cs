// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>One mesh piece: its path under <c>viewer/</c> and its box (wall-model mm).</summary>
/// <param name="File">The piece's path.</param>
/// <param name="Min">The box's lower corner.</param>
/// <param name="Max">The box's upper corner.</param>
public sealed record ScanViewerChunk(string File, double[] Min, double[] Max);
