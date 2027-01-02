// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// What this mounted hold says about being gripped: how its 3D shape is turned on the photo, which hand it is for, and
/// whether the arrow drawn on the wall counts over the shape's. See <c>Directions.HoldDirections</c>.
/// </summary>
public partial class Hold
{
    /// <summary>
    /// How far the shape is turned on the panel photo, 0 to under 360 degrees, counterclockwise from the shape's up pointing
    /// up the photo. Null when nobody has said.
    /// </summary>
    public double? TurnDeg { get; set; }

    /// <summary>The frame of the shape the turn was set on; a turn counts only while the shown shape has that frame.</summary>
    public Guid? TurnFrameId { get; set; }

    /// <summary>Which hand the hold is for.</summary>
    public HoldForHand ForHand { get; set; }

    /// <summary>True to count the arrow drawn on this wall, also where the shape has one.</summary>
    public bool UseWallArrow { get; set; }

    /// <summary>Writes the turn, or forgets it for null. The frame it was set on goes with it.</summary>
    /// <param name="degrees">Any finite angle, or null.</param>
    /// <param name="frameId">The frame of the shape it was set on, or null while shapes have none.</param>
    /// <exception cref="ArgumentException">Not a finite number: refused, the turn stays as it was.</exception>
    public void SetTurn(double? degrees, Guid? frameId = null)
    {
        if (degrees is { } given && !double.IsFinite(given))
        {
            throw new ArgumentException("A turn needs a finite number of degrees.", nameof(degrees));
        }

        // Twice the remainder: a tiny negative angle plus 360 rounds to 360.
        TurnDeg = degrees is { } angle ? ((angle % 360) + 360) % 360 : null;
        TurnFrameId = degrees is null ? null : frameId;
    }
}
