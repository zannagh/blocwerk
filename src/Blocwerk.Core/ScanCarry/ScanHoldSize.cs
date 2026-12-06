// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.ScanCarry;

/// <summary>
/// A hold's half size on the wall for the scan check's size rule (<see cref="ScanObjections"/>), measured the same way on
/// both sides: half the larger side of its outline (width, height in mm). An outline over <see cref="MaxHalfMm"/> or more
/// stretched than <see cref="MaxAspect"/>:1 is no climbing hold's but a merged or misplaced outline: its size counts as
/// unknown, so the rule does not ask about it.
/// </summary>
public static class ScanHoldSize
{
    /// <summary>The largest half size taken as a hold's (mm).</summary>
    public const double MaxHalfMm = 150;

    /// <summary>The most stretched outline taken as a hold's (longer to shorter side).</summary>
    public const double MaxAspect = 2.5;

    /// <summary>Half the outline's larger side, or null when there is no outline or it is not plausible.</summary>
    /// <param name="widthMm">The outline's width.</param>
    /// <param name="heightMm">The outline's height.</param>
    /// <returns>The half size in mm, or null (unknown).</returns>
    public static double? Half(double? widthMm, double? heightMm)
    {
        if (widthMm is not > 0 || heightMm is not > 0)
        {
            return null;
        }

        var (longer, shorter) = (Math.Max(widthMm.Value, heightMm.Value), Math.Min(widthMm.Value, heightMm.Value));
        return longer / 2 > MaxHalfMm || longer / shorter > MaxAspect ? null : longer / 2;
    }
}
