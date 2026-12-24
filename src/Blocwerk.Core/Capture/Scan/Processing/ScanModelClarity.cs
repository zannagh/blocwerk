// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Geometry;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// Whether the model a scan made is clear, so that nobody has to confirm it. A surface too many can be taken away later, a
/// missing one cannot be added: whatever may be missing asks. Clear has to be shown by the scan's report, not only not
/// contradicted: a report without one of its lists asks too.
/// </summary>
public static class ScanModelClarity
{
    /// <summary>From this much edge where the scan stops, the wall may go on there (the pipeline's own limit for its warning).</summary>
    public const double ScanEndMm = 300;

    /// <summary>From this size a left-out surface may be a part of the wall.</summary>
    public const double LeftOutM2 = 0.5;

    /// <summary>The pipeline's reason for a surface without holds that folds away from the wall: nearly always the room's wall.</summary>
    public const string Plain = "plain wall or ceiling at the climbing wall's edge";

    /// <summary>The pipeline's reasons that rule out climbing wall, or that the wall's page names instead of asking (<see cref="Plain"/>).</summary>
    private static readonly HashSet<string> Harmless = new(StringComparer.Ordinal) { "floor or mat", "underside near the floor", Plain };

    /// <summary>Why a person is asked about <paramref name="model"/>; empty when it is clear.</summary>
    public static IReadOnlyList<ScanAskReason> ReasonsToAsk(ScanCreatedModel model)
    {
        var root = JsonNode.Parse(model.Json)!.AsObject();
        var facets = model.Document.Segments.SelectMany(s => s.Facets).Select(f => f.Id).ToList();
        var noAngle = MainAngle(model.Document) is not (>= -0.5 and <= 90.5);
        if (!IsComplete(root, facets))
        {
            // The angle does not stand in the report: whether it is known can be said all the same.
            return noAngle ? [ScanAskReason.ReportIncomplete, ScanAskReason.Angle] : [ScanAskReason.ReportIncomplete];
        }

        var report = ScanCreatedModel.Report(root);
        var asks = new List<ScanAskReason>();
        Add(asks, ScanAskReason.UnsurePieces, ScanCreatedModel.Items(report, "unsure").Any());
        Add(asks, ScanAskReason.ScanEnds, facets.Any(id => ScanEnd(report, id) >= ScanEndMm));
        Add(asks, ScanAskReason.LeftOut, LeftOut(root).Any(x => x.AreaM2 >= LeftOutM2 && !Harmless.Contains(x.Reason)));
        Add(asks, ScanAskReason.Angle, noAngle);
        Add(asks, ScanAskReason.Warnings, asks.Count == 0 && Warnings(root)!.Count > 0);
        return asks;
    }

    /// <summary>What the scan left out of the model: why, and how large.</summary>
    internal static IEnumerable<(string Reason, double AreaM2)> LeftOut(JsonObject root) =>
        ScanCreatedModel.Items(ScanCreatedModel.Report(root), "leftOut")
            .Select(x => (ScanCreatedModel.Text(x["reason"]) ?? string.Empty, ScanCreatedModel.Number(x["areaM2"]) ?? 0));

    private static bool IsComplete(JsonObject root, List<string> facets)
    {
        var report = ScanCreatedModel.Report(root);
        return report?["unsure"] is JsonArray
            && report["edges"] is JsonArray
            && Warnings(root) is not null
            && report["leftOut"] is JsonArray leftOut
            && leftOut.All(x => x is JsonObject o && ScanCreatedModel.Text(o["reason"]) is { Length: > 0 } && ScanCreatedModel.Number(o["areaM2"]) is >= 0)
            && facets.All(id => Edges(report, id).Any());
    }

    private static JsonArray? Warnings(JsonObject root) => root["quality"]?["checks"]?["warnings"] as JsonArray;

    private static IEnumerable<JsonObject> Edges(JsonObject? report, string facet) =>
        ScanCreatedModel.Items(report, "edges").Where(e => ScanCreatedModel.Text(e["facet"]) == facet);

    /// <summary>How much of the facet's edge is where the scan stops, mm.</summary>
    private static double ScanEnd(JsonObject? report, string facet) =>
        Edges(report, facet).Where(e => ScanCreatedModel.Text(e["kind"]) == "coverageEnd").Sum(Length);

    private static double Length(JsonObject edge)
    {
        double At(string end, int axis) => ScanCreatedModel.Number(edge[end]![axis]) ?? 0;
        return Math.Sqrt(Math.Pow(At("toMm", 0) - At("fromMm", 0), 2) + Math.Pow(At("toMm", 1) - At("fromMm", 1), 2));
    }

    private static double? MainAngle(WallGeometryDocument document) =>
        document.Segments.FirstOrDefault() is { } main ? main.MeasuredAngleDeg ?? main.Facets.FirstOrDefault()?.MeasuredAngleDeg : null;

    private static void Add(List<ScanAskReason> asks, ScanAskReason reason, bool applies)
    {
        if (applies)
        {
            asks.Add(reason);
        }
    }
}
