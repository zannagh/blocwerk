// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>One wall segment's angle as set and as a scan measured it.</summary>
/// <param name="SegmentName">The segment's name.</param>
/// <param name="Angle">The angle an admin set, in degrees.</param>
/// <param name="MeasuredAngle">The measured angle as stored (not rounded), in degrees from vertical; negative for a slab.</param>
public sealed record WallMeasuredAngle(string SegmentName, int Angle, double MeasuredAngle)
{
    /// <summary>
    /// A measured angle for the wall document: as stored, not rounded, so the web and the app each round it once from
    /// the same value. Null stays null, and a value that is no number is left out.
    /// </summary>
    /// <param name="measured">The stored angle.</param>
    /// <returns>The angle, or null.</returns>
    public static double? Stored(double? measured) => measured is { } value && double.IsFinite(value) ? value : null;
}
