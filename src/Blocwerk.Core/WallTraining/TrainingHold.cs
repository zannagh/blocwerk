// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// One labelled hold of a training photo, as the draft and the model's proposal store it. Positions are fractions of the
/// photo, as on a wall's hold; the outline is in the <see cref="Hold.ShapePoints"/> convention.
/// </summary>
public sealed record TrainingHold
{
    public Guid Id { get; init; }

    public double X { get; init; }

    public double Y { get; init; }

    public double Radius { get; init; }

    public List<ShapePoint>? Shape { get; init; }

    /// <summary>The spline points the editor fitted the outline from, when it was drawn that way.</summary>
    public List<ShapePoint>? ShapeControls { get; init; }

    public List<List<ShapePoint>>? Holes { get; init; }

    public HoldOutlineSource? OutlineSource { get; init; }

    public string? Color { get; init; }

    public string? Name { get; init; }

    public bool OnKickboard { get; init; }

    public HoldCategory Category { get; init; }

    public HoldMaterial? Material { get; init; }

    public HoldHandType? HandType { get; init; }

    public Guid? StackedOnId { get; init; }

    /// <summary>
    /// The direction a climber pulls on it, as <see cref="Hold.PullDx"/>; null while nobody said one, never "no direction".
    /// It says nothing about the outline: drawing one vouches for nothing.
    /// </summary>
    public ShapePoint? Pull { get; init; }

    /// <summary>A pinch's axis, as <see cref="Hold.SqueezeDx"/>, by the same rules as <see cref="Pull"/>.</summary>
    public ShapePoint? Squeeze { get; init; }

    /// <summary>The detector's confidence; 0 for a hold a person added.</summary>
    public double Confidence { get; init; }

    /// <summary>The detector's box, as fractions of the photo's width and height; null for a hold a person added.</summary>
    public double? BoxWidth { get; init; }

    public double? BoxHeight { get; init; }

    /// <summary>The detector called it a volume (it labels only those, as "white").</summary>
    public bool VolumeHint { get; init; }

    /// <summary>
    /// The proposed holds this one came from when that is not simply its own id: both after a merge, the one it was cut
    /// from after a split. Null means its own id.
    /// </summary>
    public List<Guid>? Origins { get; init; }

    /// <summary>
    /// Whether a person vouched for this hold itself: true once somebody said it is right, false once they took that back.
    /// For a hold that came from a wall also what was known there: false when nobody had added it or answered for it.
    /// Null while nobody said anything, where comparing with the proposal tells.
    /// </summary>
    public bool? Vouched { get; init; }

    /// <summary>The label is as it came from the wall. Gone once somebody changes it here; saying it is right changes nothing.</summary>
    public bool? FromWall { get; init; }
}
