// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Geometry;

namespace Blocwerk.Browser.Seed;

/// <summary>Walls whose scan made a first 3D model that waits for an admin: an invented wall with three pieces the scan is not sure of.</summary>
internal static class SeedModelCheck
{
    /// <summary>A main surface at 35°, a kickboard and a side at 12°; two pieces turned to the side and one above, where the scan stops.</summary>
    private const string Model = """
        {"version": 1, "units": "mm", "dictionary": "DICT_4X4_50", "idScheme": "plan", "markerSizeMm": 80.0,
         "world": {"up": [0.0, 0.0, 1.0], "gravityKnown": true, "referenceFacet": "0", "frameSource": "features", "scaleKnown": true},
         "segments": [
          {"index": 0, "name": "Main surface", "declared": false, "measuredAngleDeg": 35.2, "angleIsGravityReference": false,
           "facets": [{"id": "0", "origin": [0.0, 0.0, 400.0], "u": [1.0, 0.0, 0.0], "v": [0.0, -0.574, 0.819], "normal": [0.0, -0.819, -0.574],
                       "measuredAngleDeg": 35.2, "yawDeg": 0.0, "extentMm": {"aMin": 0.0, "aMax": 3600.0, "bMin": 0.0, "bMax": 2800.0}, "markerIds": []}]},
          {"index": 1, "name": "Kickboard", "declared": false, "measuredAngleDeg": 0.4, "angleIsGravityReference": false,
           "facets": [{"id": "1", "origin": [0.0, 0.0, 0.0], "u": [1.0, 0.0, 0.0], "v": [0.0, 0.0, 1.0], "normal": [0.0, -1.0, 0.0],
                       "measuredAngleDeg": 0.4, "yawDeg": 0.0, "extentMm": {"aMin": 0.0, "aMax": 3600.0, "bMin": 0.0, "bMax": 400.0}, "markerIds": []}]},
          {"index": 2, "name": "Surface 2", "declared": false, "measuredAngleDeg": 12.0, "angleIsGravityReference": false,
           "facets": [{"id": "2", "origin": [3600.0, 0.0, 0.0], "u": [1.0, 0.0, 0.0], "v": [0.0, -0.208, 0.978], "normal": [0.0, -0.978, -0.208],
                       "measuredAngleDeg": 12.0, "yawDeg": 0.0, "extentMm": {"aMin": 0.0, "aMax": 1200.0, "bMin": 0.0, "bMax": 2750.0}, "markerIds": []}]}],
         "markers": [], "cameras": [],
         "quality": {
          "checks": {"warnings": ["surface 0: the scan stops along 3.6 m of its edge; the wall may go on there", "not sure if wall: 1.4 m2, leaning 0 degrees (no holds)"]},
          "scan": {
           "unsure": [
            {"reason": "no holds", "areaM2": 1.4,
             "facet": {"id": "u0", "origin": [-270.0, -591.0, 400.0], "u": [0.4154, 0.9096, 0.0], "v": [0.0, 0.0, 1.0], "normal": [0.9096, -0.4154, 0.0],
                       "measuredAngleDeg": 0.0, "yawDeg": 65.0, "extentMm": {"aMin": 0.0, "aMax": 650.0, "bMin": 0.0, "bMax": 2100.0}, "markerIds": []}},
            {"reason": "few holds", "areaM2": 2.3,
             "facet": {"id": "u1", "origin": [4800.0, 0.0, 0.0], "u": [0.4105, -0.9119, 0.0], "v": [0.0, 0.0, 1.0], "normal": [-0.9119, -0.4105, 0.0],
                       "measuredAngleDeg": 0.0, "yawDeg": -66.0, "extentMm": {"aMin": 0.0, "aMax": 950.0, "bMin": 0.0, "bMax": 2400.0}, "markerIds": []}},
            {"reason": "not joined to the wall", "areaM2": 2.7,
             "facet": {"id": "u2", "origin": [150.0, -1700.0, 2850.0], "u": [1.0, 0.0, 0.0], "v": [0.0, -0.8, 0.6], "normal": [0.0, -0.6, -0.8],
                       "measuredAngleDeg": 53.0, "yawDeg": 0.0, "extentMm": {"aMin": 0.0, "aMax": 3400.0, "bMin": 0.0, "bMax": 800.0}, "markerIds": []}}],
           "edges": [{"facet": "0", "fromMm": [3600.0, 2800.0], "toMm": [0.0, 2800.0], "kind": "coverageEnd", "sure": false, "neighbour": null},
                     {"facet": "1", "fromMm": [0.0, 0.0], "toMm": [3600.0, 0.0], "kind": "plainSurface", "sure": true, "neighbour": null},
                     {"facet": "2", "fromMm": [0.0, 0.0], "toMm": [1200.0, 0.0], "kind": "plainSurface", "sure": true, "neighbour": null}],
           "leftOut": [{"reason": "floor or mat", "areaM2": 9.1}]}}}
        """;

    /// <summary>A scan of <paramref name="wall"/> whose model waits; answers the scan. <paramref name="doubt"/>: "sure" is without any, "angle" without a measured angle and with a larger surface left out.</summary>
    public static Guid Add(BlocwerkDbContext db, ICaptureFileStore files, Wall wall, Guid ownerId, string? doubt = null)
    {
        wall.Angle = 40;
        var scan = new WallCapture
        {
            WallId = wall.Id, CreatedByUserId = ownerId, GeometryMode = WallCaptureGeometryMode.Device, Status = WallCaptureStatus.ModelProposed,
        };
        var job = new GpuJob
        {
            WallId = wall.Id, CaptureId = scan.Id, Kind = GpuJobKind.ProcessScan, Status = GpuJobStatus.Succeeded, CompletedAt = DateTimeOffset.UtcNow,
            BundlePath = "scan.zip", PreparedPath = "scan.zip", ResultPath = "result.zip", BundleSha256 = new string('0', 64),
        };
        new ScanJobFiles(files).Keep(ScanJobDocument.Create(job.Id, scan.Id, wall.Id, [], ownerId, DateTimeOffset.UtcNow));
        db.AddRange(
            scan, job,
            new WallScan
            {
                CaptureId = scan.Id, SchemaVersion = "blocwerk-scan/1", ReceivedAt = DateTimeOffset.UtcNow,
                ManifestJson = $$"""{"schemaVersion": "blocwerk-scan/1", "scanId": "{{scan.Id}}", "files": []}""",
            },
            new WallGeometryModel
            {
                WallId = wall.Id, Json = doubt switch { "sure" => WithoutDoubt(), "angle" => WithoutAngle(), _ => Model }, Source = ScanResultImporter.ProposalSource(job.Id), CreatedByUserId = ownerId,
                IsActive = false, FrameSource = WallGeometryFrameSource.Features,
            });
        return scan.Id;
    }

    /// <summary>A wall in use with the scan's model, confirmed without the unsure pieces; <paramref name="doubt"/> false: a scan that left none.</summary>
    public static void AddInUse(BlocwerkDbContext db, Wall wall, Guid ownerId, bool doubt)
    {
        var json = doubt ? Model : WithoutDoubt();
        wall.Angle = 35;
        db.WallSegments.AddRange(ScanModelEdits.Segments(wall.Id, WallGeometryDocument.Parse(json), 35));
        db.WallGeometryModels.Add(new WallGeometryModel
        {
            WallId = wall.Id, Json = json, Source = "browser-seed", CreatedByUserId = ownerId, IsActive = true, FrameSource = WallGeometryFrameSource.Features,
        });
    }

    /// <summary>The wall got another 3D model while the scan's one waited.</summary>
    public static void AddOtherModel(BlocwerkDbContext db, Guid wallId) =>
        db.WallGeometryModels.Add(new WallGeometryModel { WallId = wallId, Json = WithoutDoubt(), Source = "browser-seed", IsActive = true });

    /// <summary>Another update of the wall is open.</summary>
    public static void AddOpenUpdate(BlocwerkDbContext db, Guid wallId, Guid ownerId) =>
        db.WallUpdateSessions.Add(new WallUpdateSession
        {
            WallId = wallId, StagedGeneration = 1, CreatedByUserId = ownerId, Status = WallUpdateSessionStatus.Open,
        });

    private static string WithoutDoubt()
    {
        var root = JsonNode.Parse(Model)!;
        var end = root["quality"]!["scan"]!["edges"]![0]!;
        (end["kind"], end["sure"]) = ("plainSurface", true);
        (root["quality"]!["scan"]!["unsure"], root["quality"]!["checks"]!["warnings"]) = (new JsonArray(), new JsonArray());
        return root.ToJsonString();
    }

    private static string WithoutAngle()
    {
        var root = JsonNode.Parse(WithoutDoubt())!;
        var main = root["segments"]![0]!;
        (main["measuredAngleDeg"], main["facets"]![0]!["measuredAngleDeg"]) = (null, null);
        root["quality"]!["scan"]!["leftOut"]!.AsArray().Add(new JsonObject { ["reason"] = "clutter", ["areaM2"] = 1.2 });
        return root.ToJsonString();
    }
}
