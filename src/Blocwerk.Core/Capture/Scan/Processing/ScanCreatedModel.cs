// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// The wall model a create job made from the scan (<see cref="ScanResultChecks.CreatedModelFile"/>, already checked against
/// its listed hash by the unpacker), read and checked before it is proposed: a usable wall geometry
/// (<see cref="WallGeometryValidator"/>) framed by photo features without markers, and the scan report the confirmation
/// shows (<c>quality.scan</c>: unsure pieces with their facets, outline edges with what ends them). The runner's types do
/// not enforce the shape, so it is checked here; any fault refuses the result with the reason.
/// </summary>
/// <param name="Json">The model document as stored.</param>
/// <param name="Document">It, parsed.</param>
public sealed record ScanCreatedModel(string Json, WallGeometryDocument Document)
{
    /// <summary>What may end an outline edge; only <c>coverageEnd</c> (the scan stops there) is unsure.</summary>
    public static readonly IReadOnlySet<string> EdgeKinds = new HashSet<string>(StringComparer.Ordinal)
    {
        "fold", "plainSurface", "depthJump", "coverageEnd",
    };

    private const int MaxUnsure = 20;
    private const int MaxEdges = 1000;
    private const int MaxWarnings = 100;

    /// <summary>Reads the model from the unpacked result in <paramref name="folder"/>; throws <see cref="InvalidDataException"/>.</summary>
    public static ScanCreatedModel Read(string folder)
    {
        var path = Path.Combine(folder, ScanResultChecks.CreatedModelFile);
        Require(File.Exists(path), $"The result has no {ScanResultChecks.CreatedModelFile}.");
        return Check(Unwrap(File.ReadAllText(path)));
    }

    /// <summary>Checks <paramref name="json"/> as a scan-made model and its scan report; throws <see cref="InvalidDataException"/>.</summary>
    public static ScanCreatedModel Check(string json)
    {
        var (document, errors) = WallGlyphService.ParseAndValidate(json);
        Require(document is not null, $"The model the scan made is not usable: {string.Join(" ", errors)}");
        Require(document!.IsFeatureFrame, "The model the scan made is not framed by the scan (world.frameSource is not \"features\").");
        Require(document.Markers.Count == 0, "The model the scan made lists markers; a model found in a scan has none.");
        var root = JsonNode.Parse(json)!.AsObject();
        CheckReport(root, document);
        var allKept = ScanModelEdits.Apply(json, null, Unsure(root).Select(u => u.Id).ToList());
        var (_, keptErrors) = WallGlyphService.ParseAndValidate(allKept);
        Require(keptErrors.Count == 0, $"The model's unsure pieces are not usable facets: {string.Join(" ", keptErrors)}");
        return new ScanCreatedModel(json, document);
    }

    /// <summary>The scan report's unsure pieces: id, reason, area and the facet itself.</summary>
    internal static List<(string Id, string Reason, double AreaM2, JsonObject Facet)> Unsure(JsonObject root) =>
        Items(Report(root), "unsure").Select(u => (Text(u["facet"]?["id"])!, Text(u["reason"]) ?? string.Empty, Number(u["areaM2"]) ?? 0, (JsonObject)u["facet"]!)).ToList();

    /// <summary>The model's scan report (<c>quality.scan</c>), or null when it has none.</summary>
    internal static JsonObject? Report(JsonObject root) => root["quality"]?["scan"] as JsonObject;

    /// <summary>The objects of <paramref name="report"/>'s array <paramref name="key"/>; empty when absent.</summary>
    internal static IEnumerable<JsonObject> Items(JsonObject? report, string key) =>
        (report?[key] as JsonArray ?? []).OfType<JsonObject>();

    internal static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    internal static double? Number(JsonNode? node) => node is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : null;

    private static void CheckReport(JsonObject root, WallGeometryDocument document)
    {
        var warnings = root["quality"]?["checks"]?["warnings"];
        Require(warnings is null || (warnings is JsonArray w && w.Count <= MaxWarnings && w.All(x => Text(x) is not null)), "quality.checks.warnings is not a list of texts.");
        var report = root["quality"]?["scan"];
        if (report is null)
        {
            return;
        }

        Require(report is JsonObject, "quality.scan is not an object.");
        var kept = document.Segments.SelectMany(s => s.Facets).Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        CheckUnsure(report["unsure"], kept);
        CheckEdges(report["edges"], kept);
    }

    private static void CheckUnsure(JsonNode? unsure, HashSet<string> kept)
    {
        Require(unsure is null || (unsure is JsonArray a && a.Count <= MaxUnsure && a.All(x => x is JsonObject)), "quality.scan.unsure is not a list of pieces.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var piece in (unsure as JsonArray ?? []).OfType<JsonObject>())
        {
            var id = piece["facet"] is JsonObject facet ? Text(facet["id"]) : null; // a text or a number has no keys to ask for
            Require(id is not null && WallGeometryValidator.IsValidFacetId(id), "An unsure piece has no facet with a usable id.");
            Require(!kept.Contains(id!) && ids.Add(id!), $"The unsure piece \"{id}\" has the id of another facet.");
            Require(piece["reason"] is null || Text(piece["reason"]) is not null, $"The unsure piece \"{id}\" has a reason that is not a text.");
        }
    }

    private static void CheckEdges(JsonNode? edges, HashSet<string> kept)
    {
        Require(edges is null || (edges is JsonArray a && a.Count <= MaxEdges && a.All(x => x is JsonObject)), "quality.scan.edges is not a list of edges.");
        foreach (var edge in (edges as JsonArray ?? []).OfType<JsonObject>())
        {
            var facet = Text(edge["facet"]);
            Require(facet is not null && kept.Contains(facet), $"An outline edge names the facet \"{facet}\", which the model does not have.");
            Require(Point(edge["fromMm"]) && Point(edge["toMm"]), $"An outline edge of facet \"{facet}\" has no two-number ends.");
            Require(Text(edge["kind"]) is { } kind && EdgeKinds.Contains(kind), $"An outline edge of facet \"{facet}\" has an unknown kind ({edge["kind"]?.ToJsonString()}).");
            Require(edge["sure"] is JsonValue sure && sure.TryGetValue<bool>(out _), $"An outline edge of facet \"{facet}\" does not say whether it is sure.");
        }
    }

    private static bool Point(JsonNode? node) => node is JsonArray { Count: 2 } p && p.All(x => Number(x) is not null);

    /// <summary>The model JSON itself, also when the file holds it as an exported row (<c>{"Json": "…"}</c>).</summary>
    private static string Unwrap(string text)
    {
        try
        {
            return JsonNode.Parse(text) is JsonObject { Count: 1 } row && row["Json"] is JsonValue inner && inner.TryGetValue<string>(out var json)
                ? json
                : text;
        }
        catch (JsonException)
        {
            return text;
        }
    }

    private static void Require(bool ok, string reason)
    {
        if (!ok)
        {
            throw new InvalidDataException(reason);
        }
    }
}
