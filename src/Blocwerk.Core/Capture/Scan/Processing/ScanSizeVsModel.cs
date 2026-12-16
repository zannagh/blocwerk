// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// The scan's measured size against the wall's stored model, as the runner reports it (<c>placement.sizeVsModel</c>). Shown as
/// information only: nothing on the server applies it.
/// </summary>
/// <param name="Scale">The size the placement fitted the stored model to (0.99516: the scan is 0.484 % smaller).</param>
/// <param name="WidthMm">The main wall's width in millimetres as [stored, scan], or null when not measured.</param>
/// <param name="HeightMm">The main wall's height in millimetres as [stored, scan], or null when not measured.</param>
public sealed record ScanSizeVsModel(double Scale, IReadOnlyList<double>? WidthMm, IReadOnlyList<double>? HeightMm)
{
    /// <summary>The difference in per cent the scale stands for (negative: the scan is smaller), rounded to 0.1.</summary>
    [JsonIgnore]
    public double ScalePercent => Math.Round((Scale - 1) * 100, 1);
}
