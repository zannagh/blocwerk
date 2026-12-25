// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>Whether a place lies in a drawn section.</summary>
public static class GymMapShape
{
    /// <summary>Whether the point lies inside the closed shape; one exactly on its line may count as either.</summary>
    /// <param name="shape">The corners, or null for a section that is not drawn.</param>
    /// <param name="x">From the left.</param>
    /// <param name="y">From the top.</param>
    /// <returns>True inside.</returns>
    public static bool Contains(IReadOnlyList<GymMapPoint>? shape, double x, double y)
    {
        var inside = false;
        for (var i = 0; i < (shape?.Count ?? 0); i++)
        {
            var (a, b) = (shape![i], shape[(i + shape.Count - 1) % shape.Count]);
            if (a.Y > y != b.Y > y && x < ((b.X - a.X) * (y - a.Y) / (b.Y - a.Y)) + a.X)
            {
                inside = !inside;
            }
        }

        return inside;
    }
}
