// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>A panel photo of a scan job (<c>job.json</c>'s <c>photos[]</c>).</summary>
/// <param name="File">The package name, <c>photos/p01.heic</c>.</param>
/// <param name="Name">The name without folder and extension (<c>p01</c>): the photo's key in the result.</param>
/// <param name="Col">The panel's column ((0, 0) the centre panel, columns to the right).</param>
/// <param name="Row">The panel's row (rows downwards).</param>
public sealed record ScanJobPhoto(string File, string Name, int Col, int Row);
