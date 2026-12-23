// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// A model as the scan runner's create mode writes it (<c>findfacets/document.py</c>, <c>build</c>): version 1, no markers,
/// <c>frameSource: "features"</c>, LiDAR scale, x along the main wall, z up, origin at its bottom-left. A 3 m × 2.6 m main
/// surface overhanging 30°, a 3 m × 0.4 m kickboard below it, and one unsure side piece (<c>u0</c>), with the outline edges
/// and warnings of its scan report.
/// </summary>
internal static class ScanCreatedModelSample
{
    public const string Json = """
        {"version": 1, "units": "mm", "dictionary": "DICT_4X4_50", "idScheme": "plan", "markerSizeMm": 80.0,
         "world": {"origin": "facet 0's bottom-left corner", "up": [0.0, 0.0, 1.0], "gravityKnown": true, "referenceFacet": "0",
                   "frameSource": "features", "gravitySource": "device", "scaleKnown": true, "scaleSource": "lidar", "anchored": false},
         "segments": [
          {"index": 0, "name": "Main surface", "declared": false, "declaredAngleDeg": null, "measuredAngleDeg": 30.2,
           "declaredVsMeasuredDeg": null, "angleIsGravityReference": false,
           "facets": [{"id": "0", "origin": [0.0, 0.0, 0.0], "u": [1.0, 0.0, 0.0], "v": [0.0, -0.5, 0.866], "normal": [0.0, 0.866, 0.5],
                       "measuredAngleDeg": 30.2, "yawDeg": 0.0, "angleToReferenceFacetDeg": 0.0,
                       "extentMm": {"aMin": 0.0, "aMax": 3000.0, "bMin": 0.0, "bMax": 2600.0},
                       "outlineMm": [[0.0, 0.0], [3000.0, 0.0], [3000.0, 2600.0], [0.0, 2600.0]], "markerIds": []}]},
          {"index": 1, "name": "Kickboard", "declared": false, "declaredAngleDeg": null, "measuredAngleDeg": 0.4,
           "declaredVsMeasuredDeg": null, "angleIsGravityReference": false,
           "facets": [{"id": "1", "origin": [0.0, 0.0, -400.0], "u": [1.0, 0.0, 0.0], "v": [0.0, 0.0, 1.0], "normal": [0.0, 1.0, 0.0],
                       "measuredAngleDeg": 0.4, "yawDeg": 0.0, "angleToReferenceFacetDeg": 30.0,
                       "extentMm": {"aMin": 0.0, "aMax": 3000.0, "bMin": 0.0, "bMax": 400.0},
                       "outlineMm": [[0.0, 0.0], [3000.0, 0.0], [3000.0, 400.0], [0.0, 400.0]], "markerIds": []}]}],
         "markers": [], "cameras": [],
         "quality": {"gravity": "device accelerometer", "facetDecisions": [],
          "checks": {"declaredVsMeasuredDeg": {}, "warnings": [
            "surface 0: the scan stops along 2.6 m of its edge; the wall may go on there",
            "not sure if wall: 2.0 m2, leaning 0 degrees (not joined to the wall)"]},
          "scan": {
           "unsure": [{"reason": "not joined to the wall", "areaM2": 2.0, "views": 40, "relief": 0.07,
             "facet": {"id": "u0", "origin": [3000.0, 0.0, 0.0], "u": [0.5, -0.866, 0.0], "v": [0.0, 0.0, 1.0], "normal": [0.866, 0.5, 0.0],
                       "measuredAngleDeg": 0.0, "yawDeg": -60.0, "angleToReferenceFacetDeg": 60.0,
                       "extentMm": {"aMin": 0.0, "aMax": 1000.0, "bMin": 0.0, "bMax": 2000.0},
                       "outlineMm": [[0.0, 0.0], [1000.0, 0.0], [1000.0, 2000.0], [0.0, 2000.0]], "markerIds": []}}],
           "notes": [],
           "edges": [
            {"facet": "0", "fromMm": [0.0, 0.0], "toMm": [3000.0, 0.0], "kind": "fold", "sure": true, "neighbour": "1"},
            {"facet": "0", "fromMm": [3000.0, 0.0], "toMm": [3000.0, 2600.0], "kind": "coverageEnd", "sure": false, "neighbour": null},
            {"facet": "0", "fromMm": [3000.0, 2600.0], "toMm": [0.0, 2600.0], "kind": "plainSurface", "sure": true, "neighbour": null},
            {"facet": "0", "fromMm": [0.0, 2600.0], "toMm": [0.0, 0.0], "kind": "depthJump", "sure": true, "neighbour": null},
            {"facet": "1", "fromMm": [0.0, 0.0], "toMm": [3000.0, 0.0], "kind": "plainSurface", "sure": true, "neighbour": null}],
           "leftOut": [{"reason": "floor or mat", "areaM2": 9.1}]}}}
        """;

    /// <summary>The sample changed by <paramref name="change"/>.</summary>
    public static string With(Action<JsonObject> change)
    {
        var root = JsonNode.Parse(Json)!.AsObject();
        change(root);
        return root.ToJsonString();
    }

    /// <summary>The sample without any doubt (no unsure piece, no open edge, only the floor left out), changed by <paramref name="change"/>.</summary>
    public static string Clear(Action<JsonObject>? change = null) => With(root =>
    {
        var scan = root["quality"]!["scan"]!;
        scan["unsure"] = new JsonArray();
        (scan["edges"]![1]!["kind"], scan["edges"]![1]!["sure"]) = ("depthJump", true);
        root["quality"]!["checks"]!["warnings"] = new JsonArray();
        change?.Invoke(root);
    });
}
