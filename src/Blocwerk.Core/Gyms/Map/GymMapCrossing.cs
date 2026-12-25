// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>Whether two lines of a closed shape cross. Lines that share a corner only touch there.</summary>
internal static class GymMapCrossing
{
    public static bool Crosses(IReadOnlyList<GymMapPoint> shape)
    {
        for (var i = 0; i < shape.Count; i++)
        {
            for (var j = i + 1; j < shape.Count; j++)
            {
                if (Cross(shape[i], shape[(i + 1) % shape.Count], shape[j], shape[(j + 1) % shape.Count]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Cross(GymMapPoint a, GymMapPoint b, GymMapPoint c, GymMapPoint d) =>
        c != a && c != b && d != a && d != b && Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0;

    // Rounded, so a point on a line counts as on it and not as just beside it.
    private static int Side(GymMapPoint a, GymMapPoint b, GymMapPoint p) =>
        Math.Sign(Math.Round(((b.X - a.X) * (p.Y - a.Y)) - ((b.Y - a.Y) * (p.X - a.X)), 6));
}
