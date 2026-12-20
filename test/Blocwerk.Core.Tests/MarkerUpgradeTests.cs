// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A markerless capture of a marker wall inherits the marker model's scale and "up" through the anchors.
/// </summary>
public class MarkerUpgradeTests
{
    [Fact]
    public async Task AMarkerlessCapture_OfAMarkerWall_InheritsScaleAndUp_ThroughTheAnchorFit()
    {
        using var h = new WallTestHarness();
        var detector = new SwitchableMarkerDetector();
        using var s = MarkerlessFixture.Scenario(h, detector);
        s.Client.GeometryJson = MarkerlessFixture.MarkerDoc();
        var first = await s.StartCaptureAsync(photos: 3);
        await s.Processor.ProcessAsync(first, CancellationToken.None);
        var markerModel = await ActiveIdAsync(h);

        // The markers come down; the solver fits the anchors close enough to measure with, not to take over the frame.
        detector.Ids = [];
        s.Client.GeometryJson = AnchorFitDoc();
        var second = await MarkerlessFixture.StartAsync(s, seedWall: false);
        await s.Processor.ProcessAsync(second, CancellationToken.None);

        // The solve was given the marker model as the reference: its cameras for the anchors, its known gravity.
        var request = JsonNode.Parse(MarkerlessCaptureTests.RequestOf(
            s.Client.MultipartSubmissions.Single(m => m.Kind == MarkerlessCaptureSupport.SolveKind)))!;
        Assert.True(request["reference"]!["world"]!["gravityKnown"]!.GetValue<bool>());
        Assert.Equal(3, request["anchors"]!.AsObject().Count);

        // Stored inactive (the frame is refused), but its sizes and angles are the marker model's: after the admin
        // activates it from the history, the result card says so (no "≈" estimate, angles known).
        await using (var db = h.CreateContext())
        {
            var capture = await db.WallCaptures.SingleAsync(c => c.Id == second);
            Assert.Equal(WallCaptureStatus.StoredNotActivated, capture.Status);
            Assert.Equal(markerModel, await ActiveIdAsync(h));
            var stored = WallGeometryDocument.Parse((await db.WallGeometryModels.SingleAsync(m => m.Id == capture.GeometryModelId)).Json);
            Assert.False(stored.World!.ScaleIsEstimate);
            Assert.Equal(("anchor-fit", "anchor-fit"), (stored.World.ScaleSource, stored.World.GravitySource));
            await WallGlyphSettingsTests.Service(h).ActivateGeometryAsync(capture.GeometryModelId!.Value);
        }

        var state = await CorrectionService(h).GetStateAsync(h.WallId);
        Assert.NotNull(state);
        Assert.StartsWith("carried over from", state.Scale);
        Assert.False(state.ScaleIsEstimate);
        Assert.StartsWith("carried over from", state.Gravity);
        Assert.True(state.GravityKnown);
    }

    /// <summary>A feature model whose anchors the solver refused for the frame but used for scale and gravity.</summary>
    private static string AnchorFitDoc()
    {
        var doc = JsonNode.Parse(MarkerlessFixture.FeatureDoc(anchored: false, anchorReason: "anchor rms 45.1 mm > 35 mm"))!.AsObject();
        var world = doc["world"]!.AsObject();
        (world["scaleKnown"], world["scaleSource"], world["gravitySource"], world["gravityKnown"]) = (true, "anchor-fit", "anchor-fit", true);
        doc["quality"]!["sfm"]!["anchors"]!["usedFor"] = "scale and gravity";
        return doc.ToJsonString();
    }

    private static async Task<Guid> ActiveIdAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.WallGeometryModels.Where(m => m.IsActive).Select(m => m.Id).SingleAsync();
    }

    private static WallGeometryCorrectionService CorrectionService(WallTestHarness h) => new(
        h.DbContextFactory, h.CurrentUser, new CorrectionFollowUpQueue(), NullLogger<WallGeometryCorrectionService>.Instance);
}
