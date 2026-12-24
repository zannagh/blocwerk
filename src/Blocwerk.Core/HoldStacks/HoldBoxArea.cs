// <copyright file="HoldBoxArea.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.HoldStacks;

/// <summary>
/// How large a hold is when two overlap: the area of the box around it, in normalized units. Measured as the wall page's
/// tap does it (hold-tap-hit.js), so what a photo draws on top is what a tap picks there too.
/// </summary>
public static class HoldBoxArea
{
    /// <summary>The size of a hold.</summary>
    /// <param name="hold">The hold.</param>
    /// <returns>The area of its box.</returns>
    public static double Of(Hold hold) => Of(hold.Radius, hold.ShapePoints);

    /// <summary>The size of a panel's hold.</summary>
    /// <param name="hold">The hold.</param>
    /// <returns>The area of its box.</returns>
    public static double Of(PanelHold hold) => Of(hold.Radius, hold.ShapePoints);

    private static double Of(double radius, List<ShapePoint>? outline)
    {
        if (outline is not { Count: >= 3 })
        {
            return 4 * radius * radius;
        }

        double left = double.MaxValue, right = double.MinValue, top = double.MaxValue, bottom = double.MinValue;
        foreach (var point in outline)
        {
            left = Math.Min(left, point.Dx);
            right = Math.Max(right, point.Dx);
            top = Math.Min(top, point.Dy);
            bottom = Math.Max(bottom, point.Dy);
        }

        return (right - left) * (bottom - top);
    }
}
