// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>A marked region of a training photo: a volume, a part to ignore, or a part the owner checked.</summary>
public sealed record TrainingArea
{
    public Guid Id { get; init; }

    public TrainingAreaKind Kind { get; init; }

    /// <summary>For an ignore area: why.</summary>
    public TrainingIgnoreReason? Reason { get; init; }

    /// <summary>The outline, at least three points, in photo fractions.</summary>
    public List<TrainingPoint> Points { get; init; } = [];

    /// <summary>A checked area a later hold edit fell into: it counts again only once the owner checks it anew.</summary>
    public bool NeedsCheck { get; init; }

    /// <summary>A rectangle from two corners.</summary>
    public static List<TrainingPoint> Box(double x0, double y0, double x1, double y1)
    {
        var (left, right) = (Math.Min(x0, x1), Math.Max(x0, x1));
        var (top, bottom) = (Math.Min(y0, y1), Math.Max(y0, y1));
        return [new(left, top), new(right, top), new(right, bottom), new(left, bottom)];
    }
}
