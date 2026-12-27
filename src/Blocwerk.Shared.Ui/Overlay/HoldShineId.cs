// <copyright file="HoldShineId.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Shared.Ui.Overlay;

/// <summary>
/// The id under which <see cref="HoldShine"/> writes its outline once for its layers to draw with &lt;use&gt;. It comes
/// from the drawn geometry alone, so the prerendered page and the live render write the same id and the live render
/// changes nothing in the page. Two shines of the same geometry share it, which is fine: either copy draws the same.
/// </summary>
public static class HoldShineId
{
    private const ulong Offset = 14695981039346656037UL;
    private const ulong Prime = 1099511628211UL;

    /// <summary>The id, <c>hold-shine-</c> and 16 hex digits of an FNV-1a hash over the geometry.</summary>
    public static string For(
        double x,
        double y,
        double radius,
        bool foot,
        double footScale,
        IReadOnlyList<DocumentPoint>? points,
        IReadOnlyList<IReadOnlyList<DocumentPoint>>? holes)
    {
        var hash = Offset;
        Mix(ref hash, x);
        Mix(ref hash, y);
        Mix(ref hash, radius);
        Mix(ref hash, foot ? 1 : 0);
        Mix(ref hash, footScale);
        MixRing(ref hash, points);
        foreach (var hole in holes ?? [])
        {
            MixRing(ref hash, hole);
        }

        return "hold-shine-" + hash.ToString("x16");
    }

    private static void MixRing(ref ulong hash, IReadOnlyList<DocumentPoint>? ring)
    {
        Mix(ref hash, ring?.Count ?? -1);
        foreach (var point in ring ?? [])
        {
            Mix(ref hash, point.Dx);
            Mix(ref hash, point.Dy);
        }
    }

    // Rounded to 4 decimals (the markup writes 2), so the last bits of a computed outline, which differ between
    // platforms, do not change the id; + 0.0 turns -0 into 0.
    private static void Mix(ref ulong hash, double value)
    {
        var bits = (ulong)BitConverter.DoubleToInt64Bits(Math.Round(value, 4) + 0.0);
        for (var i = 0; i < 8; i++)
        {
            hash = (hash ^ (bits & 0xff)) * Prime;
            bits >>= 8;
        }
    }
}
