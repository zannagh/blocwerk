// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Walls;

namespace Blocwerk.Core.Tests;

/// <summary>Which photo a boulder's page opens on: the one with most of its holds, and between equals the place decides.</summary>
public sealed class BoulderStartPanelTests
{
    private static readonly WallPanelInfo TopLeft = At(-1, -1);
    private static readonly WallPanelInfo BottomLeft = At(-1, 0);
    private static readonly WallPanelInfo BottomRight = At(1, 0);

    [Fact]
    public void MostHolds_GoBeforeThePlace() => Assert.Same(BottomRight, Start((TopLeft, 2), (BottomLeft, 2), (BottomRight, 3)));

    [Fact]
    public void Equals_AreTakenLeftToRight_ThenBottomToTop_InWhateverOrderTheyCome()
    {
        Assert.Same(BottomLeft, Start((TopLeft, 3), (BottomRight, 3), (BottomLeft, 3)));
        Assert.Same(BottomLeft, Start((BottomLeft, 3), (BottomRight, 3), (TopLeft, 3)));
        Assert.Same(TopLeft, Start((BottomRight, 3), (TopLeft, 3), (BottomLeft, 1)));
    }

    [Fact]
    public void WithoutAHoldOnAnyPanel_ThereIsNone() => Assert.Null(Start((TopLeft, 0), (BottomLeft, 0)));

    private static WallPanelInfo? Start(params (WallPanelInfo Panel, int Holds)[] panels) =>
        BoulderStartPanel.Of(panels.Select(p => p.Panel), id => panels.Single(p => p.Panel.Id == id).Holds);

    private static WallPanelInfo At(int col, int row) => new(Guid.NewGuid(), col, row, true, false, 1, false, 0, null);
}
