// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// The only edits the confirmation of a scan-made model allows: the main surface's angle, and which unsure pieces belong to
/// the wall (a kept piece becomes a segment of its own). Also the segments a wall without any gets from the model.
/// </summary>
public static class ScanModelEdits
{
    /// <summary>
    /// <paramref name="json"/> with the main segment's declared angle set to <paramref name="angleDeg"/> (when given) and each
    /// unsure piece in <paramref name="keep"/> added as a segment of its own, after the model's segments.
    /// </summary>
    public static string Apply(string json, int? angleDeg, IReadOnlyCollection<string> keep)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        var segments = root["segments"] as JsonArray ?? [];
        root["segments"] = segments;
        if (angleDeg is { } angle && segments.OfType<JsonObject>().FirstOrDefault() is { } main)
        {
            main["declared"] = true;
            main["declaredAngleDeg"] = angle;
            main["declaredVsMeasuredDeg"] = ScanCreatedModel.Number(main["measuredAngleDeg"]) is { } measured ? Math.Round(angle - measured, 3) : null;
        }

        var next = segments.OfType<JsonObject>().Select(s => (int?)ScanCreatedModel.Number(s["index"]) ?? 0).DefaultIfEmpty(-1).Max() + 1;
        foreach (var (id, _, _, facet) in ScanCreatedModel.Unsure(root).Where(u => keep.Contains(u.Id)))
        {
            segments.Add(new JsonObject
            {
                ["index"] = next,
                ["name"] = $"Surface {next}",
                ["declared"] = false,
                ["measuredAngleDeg"] = facet["measuredAngleDeg"]?.DeepClone(),
                ["angleIsGravityReference"] = false,
                ["facets"] = new JsonArray(facet.DeepClone()),
                ["fromUnsurePiece"] = id,
            });
            next++;
        }

        return root.ToJsonString();
    }

    /// <summary>
    /// One segment per model segment, bound to it (<see cref="WallSegment.MarkerSegmentIndex"/>), in the model's order: the
    /// main one with <paramref name="mainAngle"/>, the others with their measured tilt and yaw.
    /// </summary>
    public static List<WallSegment> Segments(Guid wallId, WallGeometryDocument document, int mainAngle) =>
        document.Segments.Select((s, i) =>
        {
            var facet = s.Facets.FirstOrDefault();
            return new WallSegment
            {
                WallId = wallId,
                Name = Clip(s.Name ?? $"Surface {s.Index}", 64),
                Angle = i == 0 ? mainAngle : Degrees(s.MeasuredAngleDeg ?? facet?.MeasuredAngleDeg, 0, 90),
                Yaw = i == 0 ? 0 : Degrees(facet?.YawDeg, -90, 90),
                Kind = WallSegmentKind.Wall,
                SortOrder = i,
                MarkerSegmentIndex = s.Index,
            };
        }).ToList();

    /// <summary>The main surface's measured tilt, rounded into the wall's angle range (0 to 90).</summary>
    public static int SuggestedAngle(WallGeometryDocument document) =>
        Degrees(document.Segments.FirstOrDefault() is { } main ? main.MeasuredAngleDeg ?? main.Facets.FirstOrDefault()?.MeasuredAngleDeg : null, 0, 90);

    /// <summary>
    /// The facet's outline seen from the front (model x along the main wall, z up; mm): its <c>outlineMm</c>, else its
    /// extent's corners, through its plane frame. Empty when the facet has no frame.
    /// </summary>
    public static List<double[]> Front(WallGeometryFacet facet)
    {
        if (facet is not { Origin.Length: 3, U.Length: 3, V.Length: 3 })
        {
            return [];
        }

        var outline = facet.OutlineMm is { Count: > 2 } o ? o.Where(p => p.Length >= 2).ToList()
            : facet.ExtentMm is { } e ? [[e.AMin, e.BMin], [e.AMax, e.BMin], [e.AMax, e.BMax], [e.AMin, e.BMax]]
            : [];
        return outline.Select(p => FrontPoint(facet, p[0], p[1])).ToList();
    }

    /// <summary>A point of the facet's plane (a, b in mm) seen from the front: [x, z] in mm.</summary>
    public static double[] FrontPoint(WallGeometryFacet facet, double a, double b) =>
    [
        Math.Round(facet.Origin![0] + (facet.U![0] * a) + (facet.V![0] * b), 1),
        Math.Round(facet.Origin[2] + (facet.U[2] * a) + (facet.V[2] * b), 1),
    ];

    /// <summary>Width and height of the front view's box around <paramref name="outlines"/>, mm.</summary>
    public static (double WidthMm, double HeightMm) Size(IEnumerable<IReadOnlyList<double[]>> outlines)
    {
        var points = outlines.SelectMany(o => o).ToList();
        return points.Count == 0
            ? (0, 0)
            : (Math.Round(points.Max(p => p[0]) - points.Min(p => p[0]), 1), Math.Round(points.Max(p => p[1]) - points.Min(p => p[1]), 1));
    }

    private static int Degrees(double? value, int min, int max) =>
        value is { } v && double.IsFinite(v) ? Math.Clamp((int)Math.Round(v), min, max) : 0;

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];
}
