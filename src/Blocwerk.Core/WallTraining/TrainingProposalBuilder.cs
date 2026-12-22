// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Holds.Colors;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// Turns the detector's holds, their outlines and the photo's pixels into the model's proposal. Pure: no wall, no
/// database, nothing of the wall pipeline that needs one.
/// </summary>
public static class TrainingProposalBuilder
{
    /// <summary>The colour the detector gives a volume, its only label.</summary>
    public const string VolumeColor = "white";

    /// <summary>The seeds to outline, in detection order.</summary>
    public static IReadOnlyList<HoldSeed> Seeds(IReadOnlyList<DetectedHold> detected) =>
        [.. detected.Select(d => new HoldSeed(d.X, d.Y, d.Radius, d.BoxWidth, d.BoxHeight))];

    /// <summary>Turns the detector's holds into the labels a person starts from.</summary>
    /// <param name="detected">The detector's holds.</param>
    /// <param name="outlines">One outline per detected hold, in the same order; null when outlining did not run.</param>
    /// <param name="photo">The full photo, for the colours; null leaves them out.</param>
    /// <param name="model">The detector that ran.</param>
    public static TrainingLabels Build(
        IReadOnlyList<DetectedHold> detected,
        IReadOnlyList<HoldOutlineResult>? outlines,
        byte[]? photo,
        TrainingModelInfo model)
    {
        var holds = detected.Select((d, i) => Label(d, outlines is not null && i < outlines.Count ? outlines[i] : null)).ToList();
        if (photo is not null)
        {
            holds = Colored(holds, photo);
        }

        return new TrainingLabels { Holds = holds, Model = model };
    }

    private static TrainingHold Label(DetectedHold detected, HoldOutlineResult? outline)
    {
        var contour = outline?.ShapePoints is { Count: >= 3 };
        return new TrainingHold
        {
            Id = Guid.NewGuid(),
            X = detected.X,
            Y = detected.Y,
            Radius = detected.Radius,
            Shape = contour ? outline!.ShapePoints : null,
            Holes = contour && outline!.ShapeHoles is { Count: > 0 } ? outline.ShapeHoles : null,
            OutlineSource = contour ? HoldOutlineSource.AutoContour : HoldOutlineSource.AutoCircle,
            Category = HoldCategory.Hand,
            Confidence = detected.Confidence,
            BoxWidth = detected.BoxWidth,
            BoxHeight = detected.BoxHeight,
            VolumeHint = string.Equals(detected.Color, VolumeColor, StringComparison.OrdinalIgnoreCase),
        };
    }

    private static List<TrainingHold> Colored(List<TrainingHold> holds, byte[] photo)
    {
        using var pixels = HoldPhotoPixels.TryOpen(photo);
        if (pixels is null)
        {
            return holds;
        }

        return [.. holds.Select(h =>
        {
            var hold = TrainingHoldMapper.ToHold(h, Guid.Empty);
            return h with { Color = HoldColorSampler.Estimate(hold, pixels.Width, pixels.Height, pixels.At).Color };
        })];
    }
}
