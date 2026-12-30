// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>One labelled hold in a bundle. Coordinates are pixels of the bundle's image.jpg.</summary>
/// <param name="Id">The hold's id in the draft.</param>
/// <param name="Box">Left, top, width, height.</param>
/// <param name="Outline">The outer ring, clockwise or not, as the editor drew it.</param>
/// <param name="Holes">Interior rings; null when solid.</param>
/// <param name="OutlineSource">Manual, AutoContour or AutoCircle.</param>
/// <param name="Color">The hold's colour name; null when not known.</param>
/// <param name="Category">Hand or Foot.</param>
/// <param name="Material">The material, when given.</param>
/// <param name="HandType">The hand type, when given.</param>
/// <param name="StackedOn">The hold this one is screwed onto.</param>
/// <param name="Origins">The proposed holds this one came from; empty when a person added it.</param>
/// <param name="Actions">What happened to it: accepted, moved, reshaped, relabelled, added, merged, split, from-wall.</param>
/// <param name="Checked">Whether a person vouched for this label.</param>
/// <param name="CheckedBy">The rule that made it checked: whole-image, area or edited (also said to be right).</param>
public sealed record BundleHold(
    Guid Id,
    double[] Box,
    double[][] Outline,
    double[][][]? Holes,
    string OutlineSource,
    string? Color,
    string Category,
    string? Material,
    string? HandType,
    Guid? StackedOn,
    IReadOnlyList<Guid> Origins,
    IReadOnlyList<string> Actions,
    bool Checked,
    string? CheckedBy)
{
    /// <summary>
    /// The direction a climber pulls on it, as [x, y] of length 1 in pixels of image.jpg (x right, y down). Left out while
    /// nobody said one, which is not "no direction"; <see cref="Checked"/> says nothing about it.
    /// </summary>
    public double[]? Pull { get; init; }

    /// <summary>A pinch's axis in the same form. It has no front: [x, y] and [-x, -y] are the same.</summary>
    public double[]? Squeeze { get; init; }
}
