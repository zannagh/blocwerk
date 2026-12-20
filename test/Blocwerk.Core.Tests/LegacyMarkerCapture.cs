// <copyright file="LegacyMarkerCapture.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.Text.Json;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Entities;
using Blocwerk.Core.MarkerPlanning;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A capture queued the way it was before markers were retired: a Markers-mode row with detections, a plan and
/// declarations. Downstream tests can resume from an already imported historical model.
/// </summary>
internal static class LegacyMarkerCapture
{
    /// <summary>A draft row, opened without the availability gate a new capture has to pass.</summary>
    public static async Task<WallCaptureDraft> OpenDraftAsync(this CaptureScenario s)
    {
        await using (var db = s.Harness.CreateContext())
        {
            db.WallCaptures.Add(new WallCapture { WallId = s.Harness.WallId, CreatedByUserId = s.Harness.ActingUser.Id, Stage = "Uploading photos" });
            await db.SaveChangesAsync();
        }

        return (await s.Service.GetDraftAsync(s.Harness.WallId))!;
    }

    /// <summary>Detects markers in the draft's photos and suggests a declaration for every segment they show (or the plan has).</summary>
    public static async Task<CaptureDeclarations> SuggestAsync(this CaptureScenario s, Guid captureId)
    {
        await using var db = s.Harness.CreateContext();
        var layout = await LayoutAsync(db, captureId);
        var photos = await db.WallCapturePhotos.Where(p => p.CaptureId == captureId).ToListAsync();
        foreach (var photo in photos.Where(p => p.MarkersJson is null))
        {
            var bytes = await s.Files.ReadAsync(photo.StoredPath, CancellationToken.None);
            var markers = await CaptureMarkerDetection.DetectAsync(s.Detector, bytes!, layout, null, CancellationToken.None);
            photo.MarkersJson = JsonSerializer.Serialize(markers);
        }

        await db.SaveChangesAsync();
        var seen = photos
            .SelectMany(p => CaptureComputeDocuments.UsableMarkers(layout, p.MarkersJson))
            .Select(m => layout.SegmentOf(m.Id))
            .OfType<int>()
            .ToHashSet();
        return new CaptureDeclarations(
            layout.IsFromPlan
                ? layout.Segments.Select(g => new CaptureSegmentDeclaration(g.Index, g.Name, g.OverhangDeg, g.VerticalReference)).ToList()
                : seen.Order().Select(i => new CaptureSegmentDeclaration(i, CaptureDeclarationRules.DefaultName(i), null, false)).ToList(),
            []);
    }

    /// <summary>Queues the draft in Markers mode with the plan that is current for the wall (and its photos' detections).</summary>
    public static async Task QueueAsync(this CaptureScenario s, Guid captureId, CaptureDeclarations? declarations = null, string? notes = null, SplatQuality quality = SplatQuality.High)
    {
        declarations ??= await s.SuggestAsync(captureId);
        await using var db = s.Harness.CreateContext();
        var capture = await db.WallCaptures.SingleAsync(c => c.Id == captureId);
        var layout = await LayoutAsync(db, captureId);
        capture.PlanRevision = layout.IsFromPlan ? await MarkerBaselines.CurrentRevisionAsync(db, capture.WallId) : null;
        capture.PlanJson = layout.Plan is { } plan ? MarkerPlanJson.ToJson(plan) : null;
        capture.DeclarationsJson = CaptureDeclarationRules.Serialize(declarations);
        capture.Notes = notes;
        capture.SplatQuality = quality;
        capture.GeometryMode = WallCaptureGeometryMode.Markers;
        capture.Status = WallCaptureStatus.Queued;
        capture.Stage = "Waiting to start";
        capture.CreatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        s.Queue.Enqueue(captureId);
    }

    internal static async Task ImportAsync(CaptureScenario scenario, Guid captureId)
    {
        var harness = scenario.Harness;
        var imported = await WallGlyphSettingsTests.Service(harness).ImportGeometryAsync(
            harness.WallId, scenario.Client.GeometryJson, "In-app capture: first capture", WallCaptureProcessor.ModelSource(captureId));
        Assert.True(imported.Succeeded, string.Join(" ", imported.Errors));
        await using var db = harness.CreateContext();
        var capture = await db.WallCaptures.SingleAsync(c => c.Id == captureId);
        capture.GeometryModelId = imported.Model!.Id;
        await db.SaveChangesAsync();
    }

    private static async Task<WallMarkerLayout> LayoutAsync(Blocwerk.Core.Data.BlocwerkDbContext db, Guid captureId)
    {
        var capture = await db.WallCaptures.AsNoTracking().SingleAsync(c => c.Id == captureId);
        var size = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == capture.WallId).Select(w => w.MarkerSizeMm).FirstOrDefaultAsync();
        return WallMarkerLayoutResolver.Resolve(capture.PlanJson ?? await WallMarkerLayoutResolver.CurrentPlanJsonAsync(db, capture.WallId), size);
    }
}
