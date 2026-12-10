// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>
/// The hold's squeeze axis, for pinches: the line along which thumb and fingers press towards each other. It has no
/// direction (a and -a are the same axis), so it is stored with one sign (<see cref="Normalised"/>). Stored like
/// <see cref="PullDx"/>: an offset in photo fractions, of which only the direction means something.
/// </summary>
public partial class Hold
{
    /// <summary>The axis across the photo. Null (with <see cref="SqueezeDy"/>) for none.</summary>
    public double? SqueezeDx { get; set; }

    /// <summary>The axis down the photo. Null (with <see cref="SqueezeDx"/>) for none.</summary>
    public double? SqueezeDy { get; set; }

    /// <summary>The squeeze axis as an offset, or null when the hold has none.</summary>
    /// <returns>A fresh point, or null.</returns>
    public ShapePoint? GetSqueeze() =>
        SqueezeDx is { } dx && SqueezeDy is { } dy ? new ShapePoint { Dx = dx, Dy = dy } : null;

    /// <summary>Writes the squeeze axis (with its one sign), or clears it for null.</summary>
    /// <param name="squeeze">The axis, in either direction, or null for none.</param>
    /// <exception cref="ArgumentException">A zero, non-finite or overlong vector: refused, the axis stays as it was.</exception>
    public void SetSqueeze(ShapePoint? squeeze)
    {
        if (squeeze is not null && !IsValidPull(squeeze))
        {
            throw new ArgumentException("A squeeze axis needs a direction that fits on the photo.", nameof(squeeze));
        }

        (SqueezeDx, SqueezeDy) = squeeze is null ? (null, null) : Normalised(squeeze.Dx, squeeze.Dy);
    }

    /// <summary>
    /// The one sign an axis is stored with: pointing right, or straight down when it is vertical. A zero stays a plain zero
    /// (never -0.0), so the same axis always prints the same (the undo print).
    /// </summary>
    /// <param name="dx">Across.</param>
    /// <param name="dy">Down.</param>
    /// <returns>The same axis with its stored sign.</returns>
    public static (double? Dx, double? Dy) Normalised(double? dx, double? dy) =>
        dx is { } x && dy is { } y && (x < 0 || (x == 0 && y < 0)) ? (x == 0 ? 0d : -x, -y) : (dx, dy);
}
