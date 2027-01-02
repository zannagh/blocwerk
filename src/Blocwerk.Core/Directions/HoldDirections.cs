// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Directions;

/// <summary>
/// The one answer to "which direction counts for this hold, and where does it come from". It only reads: the arrow
/// stored on the wall is never written with what it says. Readers of a hold's pull or squeeze ask here.
/// </summary>
public static class HoldDirections
{
    /// <summary>The least share of a shape's direction that must lie in the photo's plane to be drawn on it.</summary>
    public const float MinInPlane = 0.35f;

    /// <summary>The directions that count.</summary>
    /// <param name="hold">What the hold stores.</param>
    /// <param name="shape">What the shown shape says, or null when it says nothing.</param>
    /// <param name="photo">The panel photo, needed to put a shape's direction on it.</param>
    public static CountedDirections Of(StoredDirections hold, ShapeDirection? shape = null, PhotoSize? photo = null)
    {
        var turned = shape is not null && photo is not null && !hold.UseWallArrow && hold.TurnDeg is not null
            && hold.TurnFrameId == shape.FrameId;
        var pull = turned ? Scanned(shape!.Pull, hold, photo!) : null;
        var squeeze = turned && shape!.Pinch is { } pinch ? Axis(Scanned(pinch.Second - pinch.First, hold, photo!)) : null;
        var wallPull = Point(hold.PullDx, hold.PullDy);
        var wallSqueeze = Point(hold.SqueezeDx, hold.SqueezeDy);
        return new(
            pull ?? wallPull,
            Source(pull, wallPull),
            squeeze ?? wallSqueeze,
            Source(squeeze, wallSqueeze),
            hold.ForHand != HoldForHand.NotSaid ? hold.ForHand : shape?.Hand ?? HoldForHand.NotSaid);
    }

    private static DirectionSource Source(ShapePoint? scan, ShapePoint? wall) =>
        scan is not null ? DirectionSource.Scan : wall is not null ? DirectionSource.Wall : DirectionSource.None;

    private static ShapePoint? Point(double? dx, double? dy) =>
        dx is { } x && dy is { } y ? new ShapePoint { Dx = x, Dy = y } : null;

    // Turned about the wall's normal, then flattened onto the photo, as long as an arrow of two radii. Null when it
    // points so far into or out of the wall that the photo has no direction to show.
    private static ShapePoint? Scanned(Vector3 way, StoredDirections hold, PhotoSize photo)
    {
        var (sin, cos) = Math.SinCos(hold.TurnDeg!.Value * Math.PI / 180);
        var x = (way.X * cos) - (way.Y * sin);
        var y = (way.X * sin) + (way.Y * cos);
        var flat = Math.Sqrt((x * x) + (y * y));
        if (flat == 0 || !(flat >= MinInPlane * way.Length()))
        {
            return null;
        }

        var length = Math.Max(hold.Radius, 0.005) * 2;
        // Rounded, so a quarter turn is straight up or across and not off by what a cosine of 90 degrees leaves.
        var (across, up) = (Math.Round(x / flat, 9), Math.Round(y / flat, 9));
        return new ShapePoint { Dx = across * length, Dy = -up * length * photo.Width / photo.Height };
    }

    // A squeeze has no direction: stored with its one sign.
    private static ShapePoint? Axis(ShapePoint? line)
    {
        var (dx, dy) = Hold.Normalised(line?.Dx, line?.Dy);
        return Point(dx, dy);
    }
}
