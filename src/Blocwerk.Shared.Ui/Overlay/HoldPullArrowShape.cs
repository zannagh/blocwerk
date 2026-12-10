// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Shared.Ui.Overlay;

/// <summary>A pull arrow in viewBox units: the shaft from (X1, Y1) to the tip (X2, Y2), and the head's two barb ends.</summary>
/// <param name="X1">The shaft's start X.</param>
/// <param name="Y1">The shaft's start Y.</param>
/// <param name="X2">The tip X.</param>
/// <param name="Y2">The tip Y.</param>
/// <param name="LeftX">One barb end X.</param>
/// <param name="LeftY">One barb end Y.</param>
/// <param name="RightX">The other barb end X.</param>
/// <param name="RightY">The other barb end Y.</param>
public sealed record HoldPullArrowShape(
    double X1, double Y1, double X2, double Y2, double LeftX, double LeftY, double RightX, double RightY)
{
    /// <summary>The head as SVG polyline points: one barb, the tip, the other barb.</summary>
    public string HeadPoints =>
        $"{HoldShapeMarkup.F(LeftX)},{HoldShapeMarkup.F(LeftY)} {HoldShapeMarkup.F(X2)},{HoldShapeMarkup.F(Y2)} "
        + $"{HoldShapeMarkup.F(RightX)},{HoldShapeMarkup.F(RightY)}";
}
