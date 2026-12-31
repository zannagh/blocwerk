// <copyright file="PanelRedetectService.Detect.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition.Remote;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Redetect;

/// <summary>The recognition part of a plan: the slow work, all of which a cancelled plan gives up.</summary>
public sealed partial class PanelRedetectService
{
    /// <summary>
    /// Detects and outlines on holds that are not stored. The outliner plans marker rows on the context it is given;
    /// they belong to the ingest of the photo, not to this dry run, so the context is cleared again.
    /// </summary>
    private async Task<List<RedetectDetection>> DetectAsync(BlocwerkDbContext db, Wall wall, WallPanel panel, CancellationToken ct)
    {
        var photo = panel.Photo!;
        using var recognitionWall = RecognitionWallScope.Begin(wall.Id);
        RecognitionWallScope.AskedBy(db.CurrentUserId);
        var detected = await holdDetectionService.DetectHoldsAsync(photo, recognitionGate, ct);
        var fresh = detected.Select(d => new Hold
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
            NeedsReview = true,
            Generation = panel.Generation,
        }).ToList();
        var enrichment = await holdEnrichment.EnrichSafelyAsync(
            db, new HoldEnrichmentRequest(photo, wall, fresh, panel.Id, panel.Generation), logger, ct);
        ct.ThrowIfCancellationRequested();
        db.ChangeTracker.Clear();
        var kept = fresh.Except(enrichment.DroppedMarkerHolds).ToList();
        var colors = await OwnRunnersOnlyWalls.AppliesAsync(db, wall.Id, ct)
            ? kept.Select(_ => (string?)null).ToList()
            : await Task.Run(() => ReadColors(photo, kept), ct);
        return [.. kept.Select((h, i) => new RedetectDetection(h, colors[i] ?? h.Color, colors[i] is not null))];
    }

    private async Task<List<IReadOnlyList<(double X, double Y)>>> MarkersOfAsync(BlocwerkDbContext db, WallPanel panel, byte[] photo, CancellationToken ct)
    {
        // Queued only for a wall with the switch; every other wall reads them in the app, as before.
        using var queued = await OwnRunnersOnlyWalls.AppliesAsync(db, panel.WallId, ct) ? RecognitionWallScope.Begin(panel.WallId) : null;
        using var reading = ServerReadScope.Begin(panel.WallId);
        return await RedetectMarkers.LoadAsync(db, panel, photo, markers, logger, ct);
    }
}
