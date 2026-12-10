// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Shared.Ui.Overlay;

namespace Blocwerk.Core.Tests;

/// <summary>Where the overlays draw a pull arrow: outside the hold, along the stored vector, whatever its length.</summary>
public class HoldPullGeometryTests
{
    [Fact]
    public void AJugsArrow_StartsBelowTheHold_AndPointsDown()
    {
        var arrow = HoldPullGeometry.Arrow(0.5, 0.5, 0.02, 0, 0.5);

        Assert.NotNull(arrow);
        Assert.Equal(50, arrow.X1, 6);
        Assert.Equal(50, arrow.X2, 6);
        Assert.True(arrow.Y1 > 52);
        Assert.True(arrow.Y2 > arrow.Y1);
    }

    [Fact]
    public void TheArrow_DoesNotDependOnTheStoredLength()
    {
        var shortArrow = HoldPullGeometry.Arrow(0.3, 0.4, 0.01, 0.01, -0.01)!;
        var longArrow = HoldPullGeometry.Arrow(0.3, 0.4, 0.01, 0.5, -0.5)!;

        Assert.Equal(shortArrow.X2, longArrow.X2, 9);
        Assert.Equal(shortArrow.Y2, longArrow.Y2, 9);
    }

    [Fact]
    public void ASqueezeAxis_DrawsTwoArrowsPointingInAtTheHold_FromOutsideIt()
    {
        var (first, second) = HoldPullGeometry.Squeeze(0.5, 0.5, 0.02, 0.03, 0)!.Value;

        Assert.True(first.X1 < first.X2 && first.X2 < 48);
        Assert.True(second.X1 > second.X2 && second.X2 > 52);
        Assert.Null(HoldPullGeometry.Squeeze(0.5, 0.5, 0.02, 0, 0));
    }

    [Fact]
    public void AVectorWithoutLength_DrawsNothing()
    {
        Assert.Null(HoldPullGeometry.Arrow(0.5, 0.5, 0.02, 0, 0));
    }
}
