// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>The box around an outline, in fractions of the photo.</summary>
internal readonly record struct TrainingWallBox(double Left, double Top, double Right, double Bottom)
{
    private double Area => (Right - Left) * (Bottom - Top);

    /// <summary>Shared over joint area, 0..1. A ratio of areas, so it does not depend on the photo's shape.</summary>
    public double Overlap(TrainingWallBox other)
    {
        var width = Math.Min(Right, other.Right) - Math.Max(Left, other.Left);
        var height = Math.Min(Bottom, other.Bottom) - Math.Max(Top, other.Top);
        if (width <= 0 || height <= 0)
        {
            return 0;
        }

        var shared = width * height;
        return shared / (Area + other.Area - shared);
    }
}
