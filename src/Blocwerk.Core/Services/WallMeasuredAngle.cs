// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>One wall segment's angle as set and as a scan measured it.</summary>
/// <param name="SegmentName">The segment's name.</param>
/// <param name="Angle">The angle an admin set, in degrees.</param>
/// <param name="MeasuredAngle">The measured angle as stored (not rounded), in degrees from vertical; negative for a slab.</param>
public sealed record WallMeasuredAngle(string SegmentName, int Angle, double MeasuredAngle)
{
    /// <summary>A measured angle to one decimal for the wall document, which is all a scan can vouch for; null stays null.</summary>
    /// <param name="measured">The stored angle.</param>
    /// <returns>The rounded angle.</returns>
    public static double? Rounded(double? measured) =>
        measured is { } value && double.IsFinite(value) ? Math.Round(value, 1, MidpointRounding.AwayFromZero) : null;
}
