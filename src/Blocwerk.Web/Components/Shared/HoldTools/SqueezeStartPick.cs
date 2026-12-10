// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>
/// Which hold a squeeze drag that started off every hold is for: a thumb lands beside a pinch as often as on it, so the
/// nearest hold whose edge is within <see cref="Reach"/> of the press is taken; none, and the editor says where to start.
/// </summary>
public static class SqueezeStartPick
{
    /// <summary>How far outside a hold's edge a press still picks it, in photo fractions.</summary>
    public const double Reach = 0.015;

    /// <summary>The hold the press at (<paramref name="x"/>, <paramref name="y"/>) picks, or null.</summary>
    /// <param name="holds">The holds on the photo.</param>
    /// <param name="x">The press across the photo, 0..1.</param>
    /// <param name="y">The press down the photo, 0..1.</param>
    /// <returns>The nearest hold within reach, or null.</returns>
    public static Hold? Nearest(IEnumerable<Hold> holds, double x, double y) =>
        holds
            .Select(h => (Hold: h, Gap: Math.Sqrt(((h.X - x) * (h.X - x)) + ((h.Y - y) * (h.Y - y))) - h.Radius))
            .Where(c => c.Gap <= Reach)
            .OrderBy(c => c.Gap)
            .Select(c => c.Hold)
            .FirstOrDefault();
}
