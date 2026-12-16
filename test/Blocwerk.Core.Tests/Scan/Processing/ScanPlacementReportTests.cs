// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// <c>result.json</c>'s <c>placement</c> block: read as the contract shapes it, absent for older runners, refused with the
/// reason when malformed, and kept with the scan in the same shape.
/// </summary>
public class ScanPlacementReportTests
{
    /// <summary>The contract's own example (an update placed by holds).</summary>
    public const string ContractExample = """
        { "method": "holds", "accuracyMm": 11.7, "grade": "good", "warnings": ["size-unpinned"], "tips": ["film-wall-ends"],
          "sizeVsModel": { "scale": 0.99516, "widthMm": [4980, 5004], "heightMm": [3500, 3517] } }
        """;

    [Fact]
    public void TheContractExample_IsRead_AndKeptInTheSameShape()
    {
        var report = ScanPlacementReport.Parse(JsonNode.Parse(ContractExample))!;

        Assert.Equal(("holds", 11.7, "good"), (report.Method, report.AccuracyMm, report.Grade));
        Assert.Equal(["size-unpinned"], report.Warnings);
        Assert.Equal(["film-wall-ends"], report.Tips);
        Assert.Equal(0.99516, report.SizeVsModel!.Scale);
        Assert.Equal([4980.0, 5004.0], report.SizeVsModel.WidthMm!);
        Assert.Equal([3500.0, 3517.0], report.SizeVsModel.HeightMm!);
        Assert.Equal(-0.5, report.SizeVsModel.ScalePercent);
        var stored = ScanPlacementReport.FromStored(report.ToJson())!;
        Assert.Equal(report.ToJson(), stored.ToJson());
        Assert.Equal(report.SizeVsModel.WidthMm, stored.SizeVsModel!.WidthMm);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    public void AnAbsentOrNullBlock_IsNoReport(string? json) =>
        Assert.Null(ScanPlacementReport.Parse(json is null ? null : JsonNode.Parse(json)));

    [Fact]
    public void AReferenceScan_NeedsOnlyMethodAndGrade_AndUnknownCodesAreKept()
    {
        var report = ScanPlacementReport.Parse(JsonNode.Parse("""
            { "method": "scan", "grade": "reference", "accuracyMm": null, "warnings": null, "tips": ["a-code-from-later"], "sizeVsModel": null, "more": 1 }
            """))!;

        Assert.Equal(("scan", (double?)null, "reference", (ScanSizeVsModel?)null), (report.Method, report.AccuracyMm, report.Grade, report.SizeVsModel));
        Assert.Empty(report.Warnings);
        Assert.Equal(["a-code-from-later"], report.Tips);
    }

    [Fact]
    public void ASizeWithoutItsMeasuredEdges_IsRead()
    {
        var report = ScanPlacementReport.Parse(JsonNode.Parse("""{ "method": "holds", "grade": "fair", "accuracyMm": 17, "sizeVsModel": { "scale": 1.004 } }"""))!;

        Assert.Equal((1.004, (IReadOnlyList<double>?)null, (IReadOnlyList<double>?)null), (report.SizeVsModel!.Scale, report.SizeVsModel.WidthMm, report.SizeVsModel.HeightMm));
    }

    [Theory]
    [InlineData("""[]""", "result.json's placement is not an object.")]
    [InlineData("""{ "method": "holds" }""", "result.json's placement.grade is not one of good, fair, poor, reference.")]
    [InlineData("""{ "method": "holds", "grade": "great" }""", "result.json's placement.grade is not one of")]
    [InlineData("""{ "grade": "good" }""", "result.json's placement.method is not one of holds, markers, scan.")]
    [InlineData("""{ "method": "guess", "grade": "good" }""", "result.json's placement.method is not one of")]
    [InlineData("""{ "method": "holds", "grade": "good", "accuracyMm": -1 }""", "result.json's placement.accuracyMm is negative.")]
    [InlineData("""{ "method": "holds", "grade": "good", "accuracyMm": "12" }""", "result.json's placement.accuracyMm is not a number.")]
    [InlineData("""{ "method": "holds", "grade": "good", "warnings": "size-unpinned" }""", "result.json's placement.warnings is not a list of strings.")]
    [InlineData("""{ "method": "holds", "grade": "good", "tips": [1] }""", "result.json's placement.tips is not a list of strings.")]
    [InlineData("""{ "method": "holds", "grade": "good", "sizeVsModel": 1 }""", "result.json's placement.sizeVsModel is not an object.")]
    [InlineData("""{ "method": "holds", "grade": "good", "sizeVsModel": {} }""", "result.json's placement.sizeVsModel.scale is missing or not above 0.")]
    [InlineData("""{ "method": "holds", "grade": "good", "sizeVsModel": { "scale": 0 } }""", "result.json's placement.sizeVsModel.scale is missing")]
    [InlineData("""{ "method": "holds", "grade": "good", "sizeVsModel": { "scale": 1, "widthMm": [4980] } }""", "result.json's placement.sizeVsModel.widthMm is not a pair")]
    [InlineData("""{ "method": "holds", "grade": "good", "sizeVsModel": { "scale": 1, "heightMm": [1, "2"] } }""", "result.json's placement.sizeVsModel.heightMm is not a pair")]
    public void AMalformedBlock_IsRefusedWithTheReason(string json, string reason)
    {
        var refused = Assert.Throws<InvalidDataException>(() => ScanPlacementReport.Parse(JsonNode.Parse(json)));

        Assert.StartsWith(reason, refused.Message);
    }

    [Fact]
    public void TooManyCodes_AreCut_ToTheFirstOnes()
    {
        var warnings = new JsonArray(Enumerable.Range(0, ScanPlacementReport.MaxCodes + 5).Select(i => (JsonNode)JsonValue.Create($"w{i}")).ToArray());
        var block = new JsonObject { ["method"] = "holds", ["grade"] = "poor", ["warnings"] = warnings };

        var report = ScanPlacementReport.Parse(block)!;

        Assert.Equal(Enumerable.Range(0, ScanPlacementReport.MaxCodes).Select(i => $"w{i}"), report.Warnings);
    }

    [Fact]
    public void BlankAndOverlongCodes_AreCleaned_NotRefused()
    {
        var long81 = new string('x', ScanPlacementReport.MaxCodeLength + 1);
        var block = new JsonObject { ["method"] = "holds", ["grade"] = "good", ["tips"] = new JsonArray("", "  ", "keep", long81) };

        var report = ScanPlacementReport.Parse(block)!;

        Assert.Equal(["keep", new string('x', ScanPlacementReport.MaxCodeLength - 1) + "…"], report.Tips);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{ "method": "holds" }""")]
    public void AnUnreadableStoredReport_IsNoReport(string? stored) => Assert.Null(ScanPlacementReport.FromStored(stored));
}
