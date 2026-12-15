// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>A surface of a proposed model.</summary>
/// <param name="Id">The facet's id; for an unsure piece the id to name when keeping it.</param>
/// <param name="Name">"Main surface", "Kickboard", "Surface 2"; for an unsure piece why it is unsure.</param>
/// <param name="AngleDeg">Measured tilt from vertical (positive leans over the climber).</param>
/// <param name="YawDeg">Turn about the vertical against the main surface, counter-clockwise seen from above.</param>
/// <param name="WidthMm">Its own width in its plane.</param>
/// <param name="HeightMm">Its own height in its plane.</param>
/// <param name="FrontMm">Its outline in the front view, [x, z] per corner.</param>
/// <param name="Reason">For an unsure piece: why the scan is not sure; else null.</param>
/// <param name="AreaM2">For an unsure piece: its area; else null.</param>
public sealed record ScanProposalFacet(
    string Id, string Name, double? AngleDeg, double? YawDeg, double WidthMm, double HeightMm, IReadOnlyList<double[]> FrontMm, string? Reason, double? AreaM2);
