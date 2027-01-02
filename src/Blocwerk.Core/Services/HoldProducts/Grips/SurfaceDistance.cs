// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;

namespace Blocwerk.Core.Services.HoldProducts.Grips;

/// <summary>How far a point is from a triangle (the closest-point walk of Ericson, Real-Time Collision Detection).</summary>
internal static class SurfaceDistance
{
    public static float Squared(Vector3 p, Vector3 a, Vector3 b, Vector3 c) => Vector3.DistanceSquared(p, Closest(p, a, b, c));

    private static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var (ab, ac, ap) = (b - a, c - a, p - a);
        var (d1, d2) = (Vector3.Dot(ab, ap), Vector3.Dot(ac, ap));
        if (d1 <= 0 && d2 <= 0)
        {
            return a;
        }

        var bp = p - b;
        var (d3, d4) = (Vector3.Dot(ab, bp), Vector3.Dot(ac, bp));
        if (d3 >= 0 && d4 <= d3)
        {
            return b;
        }

        var vc = (d1 * d4) - (d3 * d2);
        if (vc <= 0 && d1 >= 0 && d3 <= 0)
        {
            return a + (ab * Part(d1, d1 - d3));
        }

        var cp = p - c;
        var (d5, d6) = (Vector3.Dot(ab, cp), Vector3.Dot(ac, cp));
        if (d6 >= 0 && d5 <= d6)
        {
            return c;
        }

        var vb = (d5 * d2) - (d1 * d6);
        if (vb <= 0 && d2 >= 0 && d6 <= 0)
        {
            return a + (ac * Part(d2, d2 - d6));
        }

        var va = (d3 * d6) - (d5 * d4);
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
        {
            return b + ((c - b) * Part(d4 - d3, d4 - d3 + (d5 - d6)));
        }

        var whole = va + vb + vc;
        return whole > 0 ? a + (ab * (vb / whole)) + (ac * (vc / whole)) : a;
    }

    // A triangle without area divides nothing.
    private static float Part(float of, float whole) => whole > 0 ? of / whole : 0;
}
