// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>What a frozen version says about its picture, to draw over it. Coordinates are pixels of image.jpg.</summary>
/// <param name="Width">The picture's width.</param>
/// <param name="Height">The picture's height.</param>
/// <param name="WholeImageChecked">Whether the owner said every hold has an outline.</param>
/// <param name="CheckedAreas">How many checked areas count.</param>
/// <param name="Holds">The labelled holds.</param>
/// <param name="Volumes">The volumes' outlines, as SVG paths.</param>
public sealed record TrainingReviewShapes(
    int Width,
    int Height,
    bool WholeImageChecked,
    int CheckedAreas,
    IReadOnlyList<TrainingReviewShape> Holds,
    IReadOnlyList<string> Volumes);
