// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>One label of a download in pixels: class 0 a hold, class 1 a volume; holes only where the format keeps them.</summary>
public sealed record ExportLabel(int Class, double[][] Outline, double[][][]? Holes)
{
    public const int Hold = 0;
    public const int Volume = 1;

    public static readonly IReadOnlyList<string> ClassNames = ["hold", "volume"];

    /// <summary>The hold's pull direction as the bundle has it; null while nobody said one.</summary>
    public double[]? Pull { get; init; }

    /// <summary>The hold's squeeze axis, likewise.</summary>
    public double[]? Squeeze { get; init; }
}
