// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldMoves;
using Blocwerk.Core.Refresh.Diagnostics;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// The diagnostics say why an old hold was kept in place: which scan check rule asked about its pair (with its numbers), or,
/// when the matcher proposed nothing, which detection was nearest to where it should be and what became of it.
/// </summary>
public class UpdateDiagnosticsScanTests
{
    private static readonly Guid Near = Guid.NewGuid();
    private static readonly Guid Far = Guid.NewGuid();
    private static readonly Guid Alone = Guid.NewGuid();
    private static readonly Guid Linked = Guid.NewGuid();
    private static readonly Guid Twin = Guid.NewGuid();
    private static readonly Guid Dropped = Guid.NewGuid();

    [Fact]
    public void TheNearestDetection_IsMeasuredInPixelsOfTheNewPhoto()
    {
        var staged = new List<Hold> { new() { Id = Near, X = 0.52, Y = 0.5 }, new() { Id = Far, X = 0.9, Y = 0.9 } };
        var warp = new Dictionary<Guid, HoldPositionNorm> { [Alone] = new(0.5, 0.5) };

        var nearest = Assert.Single(NearestDetection.Of([Alone], warp, staged, (1000, 500), _ => 12));

        Assert.Equal((Alone, Near, 12.0), (nearest.OldHoldId, nearest.DetectionId, nearest.OldRadiusPx));
        Assert.Equal(20, nearest.DistancePx, 6);
        Assert.Empty(NearestDetection.Of([Alone], warp, [], (1000, 500), _ => 12));
    }

    [Theory]
    [InlineData("dropped", "SeenOnNeighbourPanel")]
    [InlineData("twin", "paired with another old hold")]
    [InlineData("other", "not paired")]
    public void TheNearestDetection_SaysWhatBecameOfIt(string which, string status)
    {
        var detection = which switch { "dropped" => Dropped, "twin" => Twin, _ => Far };

        var hold = Collect(detection).OldHolds.Single(h => h.OldHoldId == Alone);

        Assert.Equal(new NearestDetectionDiagnostics(detection, 20, 12, status), hold.NearestDetection);
        Assert.Null(Collect(detection).OldHolds.Single(h => h.OldHoldId == Linked).NearestDetection);
    }

    [Fact]
    public void TheReason_NamesTheScanRuleWithItsNumbers_OrTheNearestDetection()
    {
        var thresholds = UpdateDiagnosticsCollector.Thresholds(new HoldMoveOptions());
        var kept = new CarryoverDecision(Alone, CarryKind.Carried, null);
        var asked = new OldHoldDiagnostics(Alone, null, "h", [], null, null, false)
        {
            ScanObjection = new ScanObjectionDiagnostics("Colour", 0.97, true, 41.2, 3.5, 1.1, null),
        };
        var near = new OldHoldDiagnostics(Alone, null, "h", [], 0.86, null, false)
        {
            NearestDetection = new NearestDetectionDiagnostics(Dropped, 20, 12, "SeenOnNeighbourPanel"),
        };

        Assert.Equal(
            "kept in place: the scan check asked about the pair (Colour: matcher confidence 0.97, colour distance 41.2, 3.5 mm from the expected spot, size ratio 1.1)",
            UpdateDiagnosticsReasons.Of(asked, kept, thresholds));
        Assert.EndsWith(
            $"; nearest detection {Dropped.ToString("N")[..8]} 20 px from its spot (its radius 12 px), SeenOnNeighbourPanel",
            UpdateDiagnosticsReasons.Of(near, kept, thresholds));
        Assert.Equal(30, thresholds["scan.maxColour"]);
    }

    [Fact]
    public void ScanObjections_LandOnTheirOldHolds_AndNowhereElse()
    {
        var objection = new ScanObjectionDiagnostics("SpotDiffers", 0.95, true, 5, 412, 1, null);

        var diagnostics = Collect(Far).WithScanObjections(new Dictionary<Guid, ScanObjectionDiagnostics> { [Linked] = objection });

        Assert.Equal(objection, diagnostics.OldHolds.Single(h => h.OldHoldId == Linked).ScanObjection);
        Assert.Null(diagnostics.OldHolds.Single(h => h.OldHoldId == Alone).ScanObjection);
    }

    [Fact]
    public void ANearestDetectionPairedOnlyByAPairTheScanCheckTookApart_IsNoLongerPaired()
    {
        var before = Collect(Twin);

        var after = before.WithScanObjections(new Dictionary<Guid, ScanObjectionDiagnostics>(), new HashSet<Guid> { Twin });

        Assert.Equal(NearestDetectionStatus.PairedWithAnother, before.OldHolds.Single(h => h.OldHoldId == Alone).NearestDetection!.Status);
        Assert.Equal(NearestDetectionStatus.PairAskedByScanCheck, after.OldHolds.Single(h => h.OldHoldId == Alone).NearestDetection!.Status);
    }

    private static UpdateDiagnostics Collect(Guid nearest)
    {
        var panel = new LookPanel(Guid.NewGuid(), 0, 0, [], [], [], []);
        var looks = new LookOutcome();
        looks.Pairs.Add(new JudgedPair(new CarryoverProposal(Linked, Twin, 0.93, 4.0), panel, 0.81, 10, 11, true) { Look = HoldLook.Same });
        looks.Spots.Add(new JudgedSpot(Alone, panel, 0.86, 12));
        looks.Nearest.Add(new NearestDetection(Alone, nearest, 20, 12));
        var facts = new UpdateDiagnosticsFacts(
            Guid.NewGuid(), 8, AutoMatchStatus.Ok, [], [new Hold { Id = Linked, Name = "h" }, new Hold { Id = Alone, Name = "h" }],
            [new CarryoverProposal(Linked, Twin, 0.93, 4.0)], [Alone], looks,
            new Dictionary<Guid, NewHoldDiscardReason> { [Dropped] = NewHoldDiscardReason.SeenOnNeighbourPanel });
        return UpdateDiagnosticsCollector.Collect(facts, new HoldMoveOptions());
    }
}
