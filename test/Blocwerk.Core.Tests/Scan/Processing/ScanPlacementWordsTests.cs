// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Web.Components.Pages.Walls;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>What the wall's scan list says about a scan's placement report.</summary>
public class ScanPlacementWordsTests
{
    [Fact]
    public void AGoodScan_ReadsWithItsAccuracy_AndItsSizeAsInformation()
    {
        var report = new ScanPlacementReport(
            "holds", 11.5, "good", ["size-unpinned"], ["film-wall-ends"], new ScanSizeVsModel(0.99516, [4980, 5004], [3500, 3517]));

        Assert.Equal("Placed by the holds, accuracy about 11.5 mm: good.", ScanPlacementWords.Summary(report));
        Assert.Equal("Warnings: no two opposite faces of the wall confirm its size.", ScanPlacementWords.WarningLine(report));
        Assert.Equal(["Film both ends of the wall and the walls beside it."], ScanPlacementWords.TipLines(report));
        Assert.Equal(
            "The scan measured the wall 0.5 % smaller than the stored model (width 4.98 m stored, 5.00 m scanned; height 3.50 m stored, 3.52 m scanned).",
            ScanPlacementWords.SizeLine(report));
    }

    [Fact]
    public void APoorScan_ListsItsWarnings_AndAtMostThreeTipsEachOnce_UnknownCodesAsTheyAre()
    {
        var report = new ScanPlacementReport(
            "holds", 24, "poor", ["few-holds-found", "new-warning"], ["film-closer", "film-closer", "cover-whole-wall", "move-slowly", "floor-in-view"], null);

        Assert.Equal("Placed by the holds, accuracy about 24 mm: poor.", ScanPlacementWords.Summary(report));
        Assert.Equal("Warnings: few of the wall's holds were found again; new-warning.", ScanPlacementWords.WarningLine(report));
        Assert.Equal(
            ["Film closer, 1–1.5 m from the wall, so the holds stand out.", "Cover the whole wall, left to right and top to bottom.", "Move slowly, in steady light, with no one climbing."],
            ScanPlacementWords.TipLines(report));
        Assert.Null(ScanPlacementWords.SizeLine(report));
    }

    [Fact]
    public void AReferenceScan_SaysTheModelWasMadeFromIt_AndASizeWithoutEdges_GivesOnlyThePercentage()
    {
        Assert.Equal(
            "Reference scan: the wall's 3D model was made from it.",
            ScanPlacementWords.Summary(new ScanPlacementReport("scan", null, "reference", [], [], null)));
        Assert.Equal(
            "Placed by the holds, accuracy about 9 mm: reference.",
            ScanPlacementWords.Summary(new ScanPlacementReport("holds", 9, "reference", [], [], null)));
        var larger = new ScanPlacementReport("markers", null, "fair", [], [], new ScanSizeVsModel(1.008, null, null));
        Assert.Equal("Placed by the marker sheets: fair.", ScanPlacementWords.Summary(larger));
        Assert.Null(ScanPlacementWords.WarningLine(larger));
        Assert.Equal("The scan measured the wall 0.8 % larger than the stored model.", ScanPlacementWords.SizeLine(larger));
    }
}
