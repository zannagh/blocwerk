// <copyright file="PanelLinkOverviewTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests;

/// <summary>What the linking tool shows for each hold, and what the wall page's repair card counts.</summary>
public class PanelLinkOverviewTests
{
    private readonly WallPanelInfo p0 = Panel(0, generation: 2);
    private readonly WallPanelInfo p1 = Panel(1, generation: 2);
    private readonly WallPanelInfo p2 = Panel(2, generation: 2);

    [Fact]
    public void TwoLinksToDifferentPhotos_IsNotADouble()
    {
        var (a, x, z) = (NewHold(p0), NewHold(p1), NewHold(p2));

        var count = PanelLinkOverview.WallDoubles(true, [p0, p1, p2], [a, x, z], [new(a.Id, x.Id), new(a.Id, z.Id)]);

        Assert.Equal(0, count);
    }

    [Fact]
    public void TwoLinksToOnePhoto_IsADouble_ButNotForAViewerWhoCannotEdit()
    {
        var (a, x, y) = (NewHold(p0), NewHold(p1), NewHold(p1));
        List<HoldLinkPair> links = [new(a.Id, x.Id), new(y.Id, a.Id)];

        Assert.Equal(1, PanelLinkOverview.WallDoubles(true, [p0, p1], [a, x, y], links));
        Assert.Equal(0, PanelLinkOverview.WallDoubles(false, [p0, p1], [a, x, y], links));
    }

    [Fact]
    public void AnOldGenerationHold_IsNotCounted()
    {
        var a = NewHold(p0);
        var x = NewHold(p1);
        var oldOnP1 = NewHold(p1, generation: 1);

        var count = PanelLinkOverview.WallDoubles(true, [p0, p1], [a, x, oldOnP1], [new(a.Id, x.Id), new(a.Id, oldOnP1.Id)]);

        Assert.Equal(0, count);
    }

    [Fact]
    public void TheTool_ColoursAndMarksEachHold_ByItsLinks()
    {
        PanelHold a = Shown(), b = Shown(), free = Shown(), x = Shown(), y = Shown(), w = Shown();
        IReadOnlyList<PanelHold> left = [a, b, free];
        IReadOnlyList<PanelHold> right = [x, y, w];
        List<HoldLinkPair> links = [new(a.Id, x.Id), new(a.Id, y.Id), new(b.Id, Guid.NewGuid())];

        var doubles = PanelLinkOverview.Doubles(left, p0.Id, right, p1.Id, links);
        var colors = PanelLinkOverview.Colors(left, links, doubles)!;
        var marks = PanelLinkOverview.Marks(left, right, links)!;

        Assert.Equal(a.Id, Assert.Single(doubles));
        Assert.Equal((PanelLinkOverview.DoubleColor, PanelLinkOverview.LinkedColor), (colors[a.Id], colors[b.Id]));
        Assert.False(colors.ContainsKey(free.Id));
        Assert.Equal(("2", PanelLinkOverview.LinkedElsewhereMark), (marks[a.Id], marks[b.Id]));
        Assert.False(marks.ContainsKey(free.Id));
        Assert.Equal("1", PanelLinkOverview.Marks(right, left, links)![x.Id]);
        Assert.Null(PanelLinkOverview.Colors([w], links, doubles));
    }

    private static WallPanelInfo Panel(int col, int generation) =>
        new(Guid.NewGuid(), col, 0, IsLive: true, HasStaged: false, generation, IsOutdated: false);

    private static Hold NewHold(WallPanelInfo panel, int? generation = null) =>
        new() { WallPanelId = panel.Id, Generation = generation ?? panel.Generation, X = 0.5, Y = 0.5, Radius = 0.02 };

    private static PanelHold Shown() => new(Guid.NewGuid(), 0.5, 0.5, 0.02, null, HoldCategory.Hand);
}
