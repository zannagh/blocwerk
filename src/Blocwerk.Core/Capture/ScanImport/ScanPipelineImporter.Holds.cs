// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.HoldStacks;
using Blocwerk.Core.Recognition.Remote;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>The app's 2D hold detection on the imported orthophoto panels.</summary>
public sealed partial class ScanPipelineImporter
{
    /// <summary>
    /// Runs the detector and the outline enrichment on each panel, as a panel photo upload does, and gives every hold
    /// its facet position from the panel's mapping (orthophoto grid or render camera). Returns the number of holds kept.
    /// </summary>
    private async Task<int> DetectAsync(
        BlocwerkDbContext db, Wall wall, List<(WallPanel Panel, ScanPanelSource Source)> panels, CancellationToken ct)
    {
        using var scope = RecognitionWallScope.Begin(wall.Id);
        var kept = 0;
        foreach (var (panel, source) in panels)
        {
            using var photo = RecognitionPhotoScope.Begin(source.Jpeg);
            var detected = await holdDetection.DetectHoldsAsync(source.Jpeg);
            var holds = detected.Select(d =>
            {
                var at = source.Locate(d.X, d.Y);
                return new Hold
                {
                    WallId = wall.Id,
                    WallPanelId = panel.Id,
                    X = d.X,
                    Y = d.Y,
                    Radius = d.Radius,
                    DetectedBox = HoldDetectedBox.Of(d),
                    Color = d.Color,
                    Confidence = d.Confidence,
                    IsAutoDetected = true,
                    Generation = wall.CurrentGeneration,
                    FacetId = at?.FacetId,
                    PlaneAMm = at?.A,
                    PlaneBMm = at?.B,
                };
            }).ToList();
            db.Holds.AddRange(holds);
            var enrichment = await holdEnrichment.EnrichSafelyAsync(
                db, new HoldEnrichmentRequest(source.Jpeg, wall, holds, panel.Id, panel.Generation), logger);
            holds.RemoveAll(enrichment.DroppedMarkerHolds.Contains);
            await HoldStacker.StackNewAsync(db, holds);
            await db.SaveChangesAsync(ct);
            kept += holds.Count;
            logger.LogInformation("Scan import: panel ({Col},{Row}) {PanelId}: {Count} holds", source.Col, source.Row, panel.Id, holds.Count);
        }

        return kept;
    }
}
