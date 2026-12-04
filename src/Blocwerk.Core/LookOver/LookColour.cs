// <copyright file="LookColour.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.LookOver;

/// <summary>Colour arithmetic of <see cref="UnchangedLook"/>: sRGB to linear light, and linear light to CIE Lab (D65).</summary>
internal static class LookColour
{
    /// <summary>An sRGB value of 0..1 as linear light.</summary>
    public static double Linear(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

    /// <summary>Linear light of 0..1 (clipped) as CIE Lab: L of 0..100, a and b about -128..127.</summary>
    public static (double L, double A, double B) Lab(double r, double g, double b)
    {
        (r, g, b) = (Math.Clamp(r, 0, 1), Math.Clamp(g, 0, 1), Math.Clamp(b, 0, 1));
        var x = ((0.412453 * r) + (0.357580 * g) + (0.180423 * b)) / 0.950456;
        var y = (0.212671 * r) + (0.715160 * g) + (0.072169 * b);
        var z = ((0.019334 * r) + (0.119193 * g) + (0.950227 * b)) / 1.088754;
        var (fx, fy, fz) = (F(x), F(y), F(z));
        var l = y > 0.008856 ? (116 * fy) - 16 : 903.3 * y;
        return (l, 500 * (fx - fy), 200 * (fy - fz));
    }

    private static double F(double t) => t > 0.008856 ? Math.Cbrt(t) : (7.787 * t) + (16.0 / 116);
}
