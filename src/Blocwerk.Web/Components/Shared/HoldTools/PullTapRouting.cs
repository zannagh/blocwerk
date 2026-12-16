// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>
/// Where a tap goes in the Pull tool. While a hold is chosen, every tap belongs to it: a tap on another hold aims the
/// chosen one there and never chooses that other hold, which on a crowded wall was what most taps did. Escape, Done or
/// the toolbar let go of the chosen hold; a drag from any hold's centre dot still sets that hold directly.
/// </summary>
public static class PullTapRouting
{
    /// <summary>How close to the chosen hold's centre a tap means nothing, in hold radii.</summary>
    private const double DeadRadii = 0.5;

    /// <summary>Where a tap goes.</summary>
    /// <param name="chosen">The chosen hold, or null.</param>
    /// <param name="tapped">The hold under the tap, or null for the bare photo.</param>
    /// <param name="squeeze">True in Squeeze mode, where a drag across a hold draws and a tap only chooses.</param>
    /// <returns>What the tap does.</returns>
    public static PullTap Route(Guid? chosen, Guid? tapped, bool squeeze)
    {
        if (squeeze)
        {
            return tapped is null ? PullTap.None : PullTap.Choose;
        }

        if (chosen is not null)
        {
            return PullTap.Aim;
        }

        return tapped is null ? PullTap.None : PullTap.Choose;
    }

    /// <summary>
    /// The pull vector a tap at (<paramref name="tapX"/>, <paramref name="tapY"/>) gives the chosen hold: from its centre
    /// to the tap. Null for a tap on or near the centre, which has no direction worth keeping.
    /// </summary>
    /// <param name="x">The chosen hold's normalized centre X.</param>
    /// <param name="y">The chosen hold's normalized centre Y.</param>
    /// <param name="radius">The chosen hold's normalized radius.</param>
    /// <param name="tapX">The tap, normalized.</param>
    /// <param name="tapY">The tap, normalized.</param>
    /// <returns>The vector, or null.</returns>
    public static (double Dx, double Dy)? AimAt(double x, double y, double radius, double tapX, double tapY)
    {
        var (dx, dy) = (tapX - x, tapY - y);
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        return double.IsFinite(length) && length > Math.Max(radius * DeadRadii, 1e-4) ? (dx, dy) : null;
    }
}
