// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>
/// The hold's pull direction: the direction a climber pulls on it (a jug's arrow points down, an undercling's up, a
/// sidepull's sideways). Stored as the arrow's tip relative to the centre, in the convention of <see cref="ShapePoints"/>
/// (fractions of the panel photo's width and height), so it is drawn where it was dragged on a photo of any aspect.
/// Only the direction means something, not the length.
/// </summary>
public partial class Hold
{
    /// <summary>Longest pull vector stored, in photo fractions; anything longer is not a drag on the photo.</summary>
    public const double MaxPullLength = 2.0;

    /// <summary>Across the photo, from the centre to the arrow's tip. Null (with <see cref="PullDy"/>) for no direction.</summary>
    public double? PullDx { get; set; }

    /// <summary>Down the photo, from the centre to the arrow's tip. Null (with <see cref="PullDx"/>) for no direction.</summary>
    public double? PullDy { get; set; }

    /// <summary>The pull direction as an offset, or null when the hold has none.</summary>
    /// <returns>A fresh point, or null.</returns>
    public ShapePoint? GetPull() =>
        PullDx is { } dx && PullDy is { } dy ? new ShapePoint { Dx = dx, Dy = dy } : null;

    /// <summary>
    /// Writes the pull direction, or clears it for null. Either ends the model's suggestion; only clearing a hold that has no
    /// direction leaves it, because saves of other fields do that too.
    /// </summary>
    /// <param name="pull">The offset from the centre to the arrow's tip, or null for none.</param>
    /// <exception cref="ArgumentException">A zero, non-finite or overlong vector: it is refused, and the pull stays as it was.</exception>
    public void SetPull(ShapePoint? pull)
    {
        if (pull is not null && !IsValidPull(pull))
        {
            throw new ArgumentException("A pull direction needs a direction that fits on the photo.", nameof(pull));
        }

        if (pull is not null || PullDx is not null)
        {
            DropProposedPull();
        }

        PullDx = pull?.Dx;
        PullDy = pull?.Dy;
    }

    /// <summary>
    /// Forgets what belongs to the physical hold rather than to its spot on the wall: a hold marked "changed" is
    /// another hold, so its pull direction, squeeze axis, product,
    /// turn and hand are unknown.
    /// </summary>
    public void ForgetMountedHold()
    {
        PullDx = null;
        PullDy = null;
        DropProposedPull();
        SqueezeDx = null;
        SqueezeDy = null;
        SetTurn(null);
        ForHand = Enums.HoldForHand.NotSaid;
        UseWallArrow = false;
        HoldProductId = null;
        SetMemberId = null;
        Mount = null;
    }

    /// <summary>True for a vector that can be stored as a pull direction.</summary>
    /// <param name="pull">The vector.</param>
    /// <returns>Whether it has a direction and fits on the photo.</returns>
    public static bool IsValidPull(ShapePoint? pull)
    {
        if (pull is null || !double.IsFinite(pull.Dx) || !double.IsFinite(pull.Dy))
        {
            return false;
        }

        var length = Math.Sqrt((pull.Dx * pull.Dx) + (pull.Dy * pull.Dy));
        return length > 1e-6 && length <= MaxPullLength;
    }
}
