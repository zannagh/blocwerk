// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Geometry.Corrections;

namespace Blocwerk.Core.Capture.Corrections;

/// <summary>
/// The left-out pieces of a scan-made model and of the versions corrected from it. The scan report keeps them where the scan
/// saw them; corrections move only the model's surfaces, so a piece is moved by the same chain before it is used. Pure
/// functions on JSON.
/// </summary>
internal static class ScanPieces
{
    /// <summary>The pieces the model does not have as surfaces.</summary>
    public static List<ScanPiece> Offered(string json)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        var have = GeometryJson.SegmentFacets(root).Select(x => GeometryJson.Text(x.Facet, "id")).ToHashSet(StringComparer.Ordinal);
        return ScanCreatedModel.Unsure(root)
            .Select((u, i) => new ScanPiece(i + 1, u.Id, u.Reason, u.AreaM2, u.Facet))
            .Where(p => !have.Contains(p.Id))
            .ToList();
    }

    /// <summary>The piece after every step of <paramref name="chain"/>, oldest first.</summary>
    public static ScanPiece Moved(ScanPiece piece, IReadOnlyList<GeometrySimilarity> chain)
    {
        var json = new JsonObject
        {
            ["segments"] = new JsonArray(new JsonObject { ["facets"] = new JsonArray(piece.Facet.DeepClone()) }),
        }.ToJsonString();
        foreach (var step in chain)
        {
            json = WallGeometryModelTransformer.TransformDocument(json, step);
        }

        var facet = JsonNode.Parse(json)!["segments"]![0]!["facets"]![0]!.DeepClone().AsObject();
        var scale = chain.Aggregate(1.0, (s, t) => s * t.Scale);
        return piece with { Facet = facet, AreaM2 = piece.AreaM2 * scale * scale };
    }

    /// <summary>The model's next free segment index, which names the surface a piece becomes.</summary>
    public static int NextIndex(string json) =>
        (JsonNode.Parse(json)!["segments"] as JsonArray ?? []).OfType<JsonObject>()
        .Select(s => (int?)GeometryJson.Number(s, "index") ?? 0).DefaultIfEmpty(-1).Max() + 1;

    /// <summary>The piece with its tilt and turn as seen in the model: against its "up" and its main surface.</summary>
    public static ScanPiece Measured(ScanPiece piece, string json)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        var mini = new JsonObject
        {
            ["world"] = root["world"]?.DeepClone(),
            ["segments"] = new JsonArray(
                root["segments"]![0]!.DeepClone(),
                new JsonObject { ["facets"] = new JsonArray(piece.Facet.DeepClone()) }),
        };
        WallGeometryModelTransformer.RecomputeAngles(mini);
        return piece with { Facet = mini["segments"]![1]!["facets"]![0]!.DeepClone().AsObject() };
    }

    /// <summary>
    /// <paramref name="json"/> with <paramref name="piece"/> (moved and measured) as a segment of its own, as the
    /// confirmation of a first model adds a kept one, numbered <paramref name="index"/>. The scan report stays as it was.
    /// </summary>
    public static string With(string json, ScanPiece piece, int index)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        var report = ScanCreatedModel.Report(root)!;
        var kept = report["unsure"]!.DeepClone();
        var entry = report["unsure"]!.AsArray().OfType<JsonObject>()
            .First(u => GeometryJson.Text(u["facet"], "id") == piece.Id);
        entry["facet"] = piece.Facet.DeepClone();
        var added = JsonNode.Parse(ScanModelEdits.Apply(root.ToJsonString(), null, [piece.Id]))!.AsObject();
        ScanCreatedModel.Report(added)!["unsure"] = kept;
        var segment = added["segments"]!.AsArray().OfType<JsonObject>()
            .First(x => GeometryJson.Text(x, "fromUnsurePiece") == piece.Id);
        (segment["index"], segment["name"]) = (index, $"Surface {index}");
        return added.ToJsonString();
    }
}
