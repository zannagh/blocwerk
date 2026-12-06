// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.ScanCarry;

/// <summary>
/// A hold's half size on the wall for the scan check's size rule (<see cref="ScanObjections"/>), measured the same way on
/// both sides: half the larger side of its outline (width, height in mm). An OLD outline over <see cref="MaxOldHalfMm"/> is
/// no climbing hold's but a merged or misplaced outline (the old data is known to hold some): its size counts as unknown, so
/// the rule does not ask about it. A NEW outline is never capped: a big or long one is a real change (a hold swapped for a
/// volume, a long edge) and is compared like any other.
/// </summary>
public static class ScanHoldSize
{
    /// <summary>The largest half size taken as an old hold's (mm).</summary>
    public const double MaxOldHalfMm = 150;

    /// <summary>The old hold's half size: half its outline's larger side, or null without an outline or over the cap.</summary>
    /// <param name="widthMm">The outline's width.</param>
    /// <param name="heightMm">The outline's height.</param>
    /// <returns>The half size in mm, or null (unknown).</returns>
    public static double? Old(double? widthMm, double? heightMm) =>
        Outline(widthMm, heightMm) is { } half && half <= MaxOldHalfMm ? half : null;

    /// <summary>The new hold's half size: half its outline's larger side, or its circle on the photo without an outline.</summary>
    /// <param name="widthMm">The outline's width.</param>
    /// <param name="heightMm">The outline's height.</param>
    /// <param name="circle">The half size of its circle on the photo, measured on the wall (mm), used without an outline.</param>
    /// <returns>The half size in mm, or null (unknown).</returns>
    public static double? New(double? widthMm, double? heightMm, Func<double?> circle) =>
        Outline(widthMm, heightMm) ?? circle();

    private static double? Outline(double? widthMm, double? heightMm) =>
        widthMm is > 0 && heightMm is > 0 ? Math.Max(widthMm.Value, heightMm.Value) / 2 : null;
}
