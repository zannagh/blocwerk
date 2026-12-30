// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>One label of a download in pixels: class 0 a hold, class 1 a volume; holes only where the format keeps them.</summary>
public sealed record ExportLabel(int Class, double[][] Outline, double[][][]? Holes)
{
    public const int Hold = 0;
    public const int Volume = 1;

    public static readonly IReadOnlyList<string> ClassNames = ["hold", "volume"];

    /// <summary>The outline is only the box: its owner gave no outline for training.</summary>
    public bool IsBox { get; init; }

    /// <summary>The label's box alone, without its outline, holes and arrows.</summary>
    public ExportLabel Boxed()
    {
        var box = Bundles.BundleGeometry.Box(Outline);
        var (right, bottom) = (box[0] + box[2], box[1] + box[3]);
        return new ExportLabel(Class, [[box[0], box[1]], [right, box[1]], [right, bottom], [box[0], bottom]], null) { IsBox = true };
    }

    /// <summary>The hold's pull direction as the bundle has it; null while nobody said one.</summary>
    public double[]? Pull { get; init; }

    /// <summary>The hold's squeeze axis, likewise.</summary>
    public double[]? Squeeze { get; init; }
}
