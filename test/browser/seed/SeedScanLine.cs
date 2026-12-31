// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Runners;
using Blocwerk.Core.WallUndo;

namespace Blocwerk.Browser.Seed;

/// <summary>Walls without a photo, each with its first 3D scan in another state, and a plain member on all of them.</summary>
internal static class SeedScanLine
{
    /// <summary>A clear scan's model: a main surface at 32°, a side surface that leans back, and a plain surface left out.</summary>
    private const string ClearModel = """
        {"version": 1, "units": "mm", "dictionary": "DICT_4X4_50", "idScheme": "plan", "markerSizeMm": 80.0,
         "world": {"up": [0.0, 0.0, 1.0], "gravityKnown": true, "referenceFacet": "0", "frameSource": "features", "scaleKnown": true},
         "segments": [
          {"index": 0, "name": "Main surface", "declared": false, "measuredAngleDeg": 32.1, "angleIsGravityReference": false,
           "facets": [{"id": "0", "origin": [0.0, 0.0, 0.0], "u": [1.0, 0.0, 0.0], "v": [0.0, -0.53, 0.848], "normal": [0.0, 0.848, 0.53],
                       "measuredAngleDeg": 32.1, "yawDeg": 0.0, "extentMm": {"aMin": 0.0, "aMax": 3000.0, "bMin": 0.0, "bMax": 2600.0}, "markerIds": []}]},
          {"index": 1, "name": "Surface 2", "declared": false, "measuredAngleDeg": -8.0, "angleIsGravityReference": false,
           "facets": [{"id": "1", "origin": [3000.0, 0.0, 0.0], "u": [1.0, 0.0, 0.0], "v": [0.0, 0.139, 0.99], "normal": [0.0, 0.99, -0.139],
                       "measuredAngleDeg": -8.0, "yawDeg": 0.0, "extentMm": {"aMin": 0.0, "aMax": 1000.0, "bMin": 0.0, "bMax": 2600.0}, "markerIds": []}]}],
         "markers": [], "cameras": [],
         "quality": {"scan": {"unsure": [], "edges": [], "leftOut": [{"reason": "plain wall or ceiling at the climbing wall's edge", "areaM2": 3.2}]}}}
        """;

    /// <summary>What a confirmed first scan leaves: one panel photo with four holds, its model and its applied update.</summary>
    public static void AddOnlyScan(BlocwerkDbContext db, Wall wall, Guid ownerId)
    {
        var panel = db.WallPanels.Local.Single(p => p.WallId == wall.Id);
        (wall.CurrentGeneration, panel.Generation, wall.Photo, wall.PhotoContentType) = (1, 1, panel.Photo, panel.PhotoContentType);
        for (var i = 0; i < 4; i++)
        {
            db.Holds.Add(new Hold { WallId = wall.Id, WallPanelId = panel.Id, Generation = 1, X = 0.2 + (0.2 * i), Y = 0.5, Radius = 0.04, IsAutoDetected = true });
        }

        var brought = db.Holds.Local.Where(h => h.WallId == wall.Id).ToDictionary(h => h.Id, _ => string.Empty);
        var now = DateTimeOffset.UtcNow;
        var scan = new WallCapture
        {
            WallId = wall.Id, CreatedByUserId = ownerId, GeometryMode = WallCaptureGeometryMode.Device, Status = WallCaptureStatus.Imported,
        };
        var job = new GpuJob
        {
            WallId = wall.Id, CaptureId = scan.Id, Kind = GpuJobKind.ProcessScan, Status = GpuJobStatus.Succeeded, CompletedAt = now, InstalledAt = now,
            BundlePath = "scan.zip", PreparedPath = "scan.zip", BundleSha256 = new string('0', 64),
        };
        var model = new WallGeometryModel { WallId = wall.Id, Json = "{}", Source = $"scan job {job.Id}", IsActive = true };
        var session = new WallUpdateSession
        {
            WallId = wall.Id, StagedGeneration = 1, CreatedByUserId = ownerId, Status = WallUpdateSessionStatus.Promoted, ScanModelId = model.Id,
        };
        db.AddRange(
            scan, job, model, session,
            new WallUpdateRecord
            {
                WallId = wall.Id, SessionId = session.Id, FromGeneration = 0, ToGeneration = 1, StartedAt = now, AppliedByUserId = ownerId,
                AfterJson = new WallState([], [], [panel.Id], brought, false).ToJson(),
            });
    }

    /// <summary>The same wall after somebody added a hold by hand: it cannot start again.</summary>
    public static void AddScanWithOwnHold(BlocwerkDbContext db, Wall wall, Guid ownerId)
    {
        AddOnlyScan(db, wall, ownerId);
        var panel = db.WallPanels.Local.Single(p => p.WallId == wall.Id);
        db.Holds.Add(new Hold { WallId = wall.Id, WallPanelId = panel.Id, Generation = 1, X = 0.5, Y = 0.2, Radius = 0.04 });
    }

    /// <summary>The same wall when its scan went live by itself: nobody has checked its holds yet, and a plain member sees it too.</summary>
    public static void AddUncheckedScan(BlocwerkDbContext db, Wall wall, Guid ownerId, Guid memberId)
    {
        AddOnlyScan(db, wall, ownerId);
        (wall.LookOverPendingSince, wall.LookOverGeneration) = (DateTimeOffset.UtcNow, 1);
        var model = db.WallGeometryModels.Local.Single(m => m.WallId == wall.Id);
        (model.Json, model.Notes, wall.Angle) = (ClearModel, $"Made from a scan; {ScanResultImporter.ByItselfNote}.", 32);
        var session = db.WallUpdateSessions.Local.Single(s => s.WallId == wall.Id);
        var summary = new RefreshSummary(0, 0, 0, 4, 0, 0, 0, 0, 0, ["Centre panel"], AppliedByItself: true);
        db.AddRange(
            new WallMember { WallId = wall.Id, UserId = memberId, Role = WallRole.Member },
            new WallSegment { WallId = wall.Id, Name = "Main surface", Angle = 32, MarkerSegmentIndex = 0 },
            new WallSegment { WallId = wall.Id, Name = "Surface 2", Angle = 0, SortOrder = 1, MarkerSegmentIndex = 1 },
            new WallRefresh
            {
                WallId = wall.Id, CreatedByUserId = ownerId, Status = WallRefreshStatus.Done, UpdateSessionId = session.Id,
                SummaryJson = RefreshTimeline.Write(summary), CompletedAt = DateTimeOffset.UtcNow,
            });
    }

    /// <summary>A new wall whose clear scan made the model by itself, but whose update waits in the review for a person.</summary>
    public static void AddScanInReview(BlocwerkDbContext db, Wall wall, Guid ownerId)
    {
        var panel = db.WallPanels.Local.Single(p => p.WallId == wall.Id);
        (panel.StagedPhoto, panel.StagedPhotoContentType, panel.Photo, panel.PhotoContentType, panel.Generation) = (panel.Photo, panel.PhotoContentType, null, null, 1);
        wall.Angle = 32;
        var model = new WallGeometryModel
        {
            WallId = wall.Id, Json = ClearModel, Source = "scan job", Notes = $"Made from a scan; {ScanResultImporter.ByItselfNote}.", IsActive = true,
        };
        var session = new WallUpdateSession
        {
            WallId = wall.Id, StagedGeneration = 1, CreatedByUserId = ownerId, Status = WallUpdateSessionStatus.Open, ScanModelId = model.Id,
        };
        for (var i = 0; i < 4; i++)
        {
            db.Holds.Add(new Hold
            {
                WallId = wall.Id, WallPanelId = panel.Id, Generation = 1, X = 0.2 + (0.2 * i), Y = 0.5, Radius = 0.04, IsAutoDetected = true, NeedsReview = true, Confidence = 0.5,
            });
        }

        db.AddRange(
            model, session,
            new WallSegment { WallId = wall.Id, Name = "Main surface", Angle = 32, MarkerSegmentIndex = 0 },
            new WallSegment { WallId = wall.Id, Name = "Surface 2", Angle = 0, SortOrder = 1, MarkerSegmentIndex = 1 },
            new WallRefresh
            {
                WallId = wall.Id, CreatedByUserId = ownerId, Status = WallRefreshStatus.ReadyToApply, UpdateSessionId = session.Id,
                SummaryJson = RefreshTimeline.Write(new RefreshSummary(0, 0, 0, 4, 0, 0, 0, 0, 0, ["Centre panel"])),
            });
    }

    public static void Add(BlocwerkDbContext db, Guid ownerId, Guid memberId, Guid runs, Guid model, Guid failed, Guid updateFailed, Guid notChecked)
    {
        AddScan(runs, WallCaptureStatus.Processing);
        AddScan(model, WallCaptureStatus.ModelProposed);
        var failedScan = AddScan(failed, WallCaptureStatus.ProcessingFailed, RunnerFailureWords.PhotoNotPlaced);
        db.WallScans.Add(new WallScan
        {
            CaptureId = failedScan.Id, SchemaVersion = "blocwerk-scan/1", ReceivedAt = DateTimeOffset.UtcNow,
            ManifestJson = $$"""
                {"schemaVersion":"blocwerk-scan/1","scanId":"{{failedScan.Id}}",
                 "files":[{"name":"photos/front.jpg"},{"name":"photos/side.jpg"}],
                 "panelPhotos":[{"file":"photos/front.jpg","col":0,"row":0}]}
                """,
        });
        AddRun(updateFailed, WallRefreshStatus.Failed, "The holds could not be saved. Please try again.");
        AddRun(notChecked, WallRefreshStatus.Discarded, "Discarded after a day without activity.");

        // As the update worker leaves them: the run ended and its update session is closed.
        void AddRun(Guid wallId, WallRefreshStatus status, string error)
        {
            var scan = AddScan(wallId, WallCaptureStatus.Imported);
            var now = DateTimeOffset.UtcNow;
            var session = new WallUpdateSession
            {
                WallId = wallId, StagedGeneration = 1, CreatedByUserId = ownerId, Status = WallUpdateSessionStatus.Discarded,
            };
            db.AddRange(
                session,
                new GpuJob
                {
                    WallId = wallId, CaptureId = scan.Id, Kind = GpuJobKind.ProcessScan, Status = GpuJobStatus.Succeeded, CompletedAt = now, InstalledAt = now,
                    BundlePath = "scan.zip", PreparedPath = "scan.zip", BundleSha256 = new string('0', 64),
                },
                new WallRefresh
                {
                    WallId = wallId, CreatedByUserId = ownerId, Status = status, Error = error, UpdateSessionId = session.Id,
                    CreatedAt = now.AddMinutes(-1), CompletedAt = now,
                });
        }

        WallCapture AddScan(Guid wallId, WallCaptureStatus status, string? error = null)
        {
            db.WallMembers.Add(new WallMember { WallId = wallId, UserId = memberId, Role = WallRole.Member });
            var scan = new WallCapture
            {
                WallId = wallId, CreatedByUserId = ownerId, GeometryMode = WallCaptureGeometryMode.Device, Status = status, Error = error,
            };
            db.WallCaptures.Add(scan);
            return scan;
        }
    }
}
