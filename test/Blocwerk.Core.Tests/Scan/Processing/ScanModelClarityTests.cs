// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>When a scan's model is clear enough to go on without a person, and why not when it is not.</summary>
public sealed class ScanModelClarityTests
{
    [Fact]
    public void AModelWithoutAnyDoubt_IsClear() => Assert.Empty(Asks(_ => { }));

    [Fact]
    public void TheSampleWithItsUnsurePieceAndItsOpenEdge_Asks() =>
        Assert.Equal([ScanAskReason.UnsurePieces, ScanAskReason.ScanEnds], ScanModelClarity.ReasonsToAsk(ScanCreatedModel.Check(ScanCreatedModelSample.Json)));

    [Theory]
    [InlineData("unsure")]
    [InlineData("edges")]
    [InlineData("leftOut")]
    [InlineData("warnings")]
    public void AReportWithoutOneOfItsLists_Asks(string list) =>
        Assert.Equal([ScanAskReason.ReportIncomplete], Asks(root => (list == "warnings" ? Checks(root) : Report(root)).Remove(list)));

    [Fact]
    public void ASurfaceWithoutAnyEdge_Asks() =>
        Assert.Equal([ScanAskReason.ReportIncomplete], Asks(root => Report(root)["edges"]!.AsArray().RemoveAt(Report(root)["edges"]!.AsArray().Count - 1)));

    [Theory]
    [InlineData("""{"reason": "clutter"}""")]
    [InlineData("""{"areaM2": 0.1}""")]
    [InlineData("""{"reason": 3, "areaM2": 0.1}""")]
    [InlineData("\"floor or mat\"")]
    public void ALeftOutPieceWithoutAReasonOrASize_Asks(string piece) =>
        Assert.Equal([ScanAskReason.ReportIncomplete], Asks(root => Report(root)["leftOut"]!.AsArray().Add(JsonNode.Parse(piece))));

    [Theory]
    [InlineData("floor or mat", 9.1, true)]
    [InlineData("underside near the floor", 2.0, true)]
    [InlineData(ScanModelClarity.Plain, 3.2, true)]
    [InlineData("clutter", 0.49, true)]
    [InlineData("clutter", 0.5, false)]
    [InlineData("in front of a bigger surface", 0.9, false)]
    [InlineData("a reason of a later version", 0.5, false)]
    public void OnlyALargePieceThatMayBeWall_Asks(string reason, double areaM2, bool clear) =>
        Assert.Equal(
            clear ? [] : [ScanAskReason.LeftOut],
            Asks(root => Report(root)["leftOut"]!.AsArray().Add(new JsonObject { ["reason"] = reason, ["areaM2"] = areaM2 })));

    [Theory]
    [InlineData(299, true)]
    [InlineData(300, false)]
    public void AnEdgeWhereTheScanStops_AsksFrom30Centimetres(double lengthMm, bool clear) =>
        Assert.Equal(clear ? [] : [ScanAskReason.ScanEnds], Asks(root => ScanEnd(root, "0", lengthMm)));

    [Fact]
    public void ScanEndsOfOneSurfaceAreAddedUp_ThoseOfTwoAreNot()
    {
        Assert.Equal([ScanAskReason.ScanEnds], Asks(root => { ScanEnd(root, "0", 200); ScanEnd(root, "0", 200); }));
        Assert.Empty(Asks(root => { ScanEnd(root, "0", 200); ScanEnd(root, "1", 200); }));
    }

    [Fact]
    public void AWarningNothingElseExplains_Asks() =>
        Assert.Equal([ScanAskReason.Warnings], Asks(root => Checks(root)["warnings"]!.AsArray().Add("something new")));

    [Theory]
    [InlineData(-0.5, true)]
    [InlineData(-0.6, false)]
    [InlineData(90.5, true)]
    [InlineData(90.6, false)]
    [InlineData(null, false)]
    public void TheMainSurfacesAngle_MustBeOneAWallCanHave(double? angle, bool clear) =>
        Assert.Equal(clear ? [] : [ScanAskReason.Angle], Asks(root =>
        {
            root["segments"]![0]!["measuredAngleDeg"] = angle;
            root["segments"]![0]!["facets"]![0]!["measuredAngleDeg"] = angle;
        }));

    [Fact]
    public void AnUnknownAngle_IsSaidBesideAnIncompleteReport() =>
        Assert.Equal([ScanAskReason.ReportIncomplete, ScanAskReason.Angle], Asks(root =>
        {
            Report(root).Remove("leftOut");
            root["segments"]![0]!["measuredAngleDeg"] = null;
            root["segments"]![0]!["facets"]![0]!["measuredAngleDeg"] = null;
        }));

    private static IReadOnlyList<ScanAskReason> Asks(Action<JsonObject> change) =>
        ScanModelClarity.ReasonsToAsk(ScanCreatedModel.Check(ScanCreatedModelSample.Clear(change)));

    private static JsonObject Report(JsonObject root) => root["quality"]!["scan"]!.AsObject();

    private static JsonObject Checks(JsonObject root) => root["quality"]!["checks"]!.AsObject();

    private static void ScanEnd(JsonObject root, string facet, double lengthMm) => Report(root)["edges"]!.AsArray().Add(new JsonObject
    {
        ["facet"] = facet, ["fromMm"] = new JsonArray(0.0, 0.0), ["toMm"] = new JsonArray(0.0, lengthMm), ["kind"] = "coverageEnd", ["sure"] = false,
    });
}
