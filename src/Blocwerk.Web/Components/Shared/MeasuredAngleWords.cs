// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// A measured wall angle in words. Unlike <see cref="WallAngleRange.Label"/>, which names a slider position from 0 to 90,
/// a measurement has a sign and may fall outside that range: a negative angle is a slab, a small positive one a slight
/// overhang (never "slab-ish"), and one past a roof is given as its number only.
/// </summary>
public static class MeasuredAngleWords
{
    /// <summary>Closer to vertical than this, in degrees, is measuring noise.</summary>
    public const int Vertical = 2;

    /// <summary>The angle in words: "vertical", "8° slab", "8°, slight overhang", "44°, overhang", "120°".</summary>
    /// <param name="measured">The measured angle as stored, in degrees from vertical; negative for a slab.</param>
    /// <returns>The words, for the angle rounded to a whole degree.</returns>
    public static string Text(double measured)
    {
        var angle = (int)Math.Round(measured, MidpointRounding.AwayFromZero);
        if (Math.Abs(angle) <= Vertical)
        {
            return "vertical";
        }

        return angle switch
        {
            < 0 => $"{-angle}° slab",
            < 15 => $"{angle}°, slight overhang",
            < 35 => $"{angle}°, gentle overhang",
            < 60 => $"{angle}°, overhang",
            < 80 => $"{angle}°, steep overhang",
            <= WallAngleRange.Max => $"{angle}°, roof",
            _ => $"{angle}°",
        };
    }

    /// <summary>One segment's line: the set angle, then the measured one. The segment is named only among several.</summary>
    /// <param name="angle">The segment.</param>
    /// <param name="named">Whether to lead with the segment's name.</param>
    /// <returns>The line, e.g. "Wall angle: set 45° · measured 44°, overhang".</returns>
    public static string Line(WallMeasuredAngle angle, bool named) =>
        $"{(named ? angle.SegmentName : "Wall angle")}: set {angle.Angle}° · measured {Text(angle.MeasuredAngle)}";
}
