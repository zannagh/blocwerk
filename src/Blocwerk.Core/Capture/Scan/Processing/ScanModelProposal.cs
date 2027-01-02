// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Blocwerk.Core.Geometry;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// A wall's first 3D model as a scan proposed it, for the person who confirms it. Lengths are mm in the model's front view:
/// x along the main wall from its left edge, z up from its bottom edge.
/// </summary>
/// <param name="ScanId">The scan it was made from.</param>
/// <param name="JobId">The job that made it.</param>
/// <param name="ModelId">The proposed (not yet active) model.</param>
/// <param name="WidthMm">Width of the kept surfaces' front view.</param>
/// <param name="HeightMm">Height of the kept surfaces' front view.</param>
/// <param name="AngleDeg">The main surface's measured tilt from vertical, rounded into 0 to 90: what confirming without an angle keeps.</param>
/// <param name="Facets">The surfaces that are part of the wall, the main one first.</param>
/// <param name="Unsure">Surfaces the scan is not sure belong to the wall: confirm keeps only those named.</param>
/// <param name="Edges">What ends each surface's outline; an unsure edge is where the scan stops.</param>
/// <param name="Warnings">Plain lines about doubts in the scan.</param>
/// <param name="ConfirmBlocked">Why the reader cannot confirm it, a sentence; null when they can.</param>
/// <param name="AskedBecause">Why it did not go on by itself, names of <see cref="ScanAskReason"/>; empty for one proposed before that was written down.</param>
/// <param name="ChecksModelId">Confirming and discarding take the model's id and refuse when another model waits; a server without this refuses or ignores the id.</param>
public sealed record ScanModelProposal(
    Guid ScanId,
    Guid JobId,
    Guid ModelId,
    double WidthMm,
    double HeightMm,
    int AngleDeg,
    IReadOnlyList<ScanProposalFacet> Facets,
    IReadOnlyList<ScanProposalFacet> Unsure,
    IReadOnlyList<ScanProposalEdge> Edges,
    IReadOnlyList<string> Warnings,
    string? ConfirmBlocked = null,
    IReadOnlyList<string>? AskedBecause = null,
    bool ChecksModelId = true)
{
    /// <summary>The proposal of model <paramref name="modelId"/> (its stored <paramref name="json"/>).</summary>
    public static ScanModelProposal From(Guid scanId, Guid jobId, Guid modelId, string json)
    {
        var document = WallGeometryDocument.Parse(json);
        var root = JsonNode.Parse(json)!.AsObject();
        var facets = document.Segments.SelectMany(s => s.Facets.Select(f => Facet(f, s.Name, null, null))).ToList();
        var unsure = ScanCreatedModel.Unsure(root)
            .Select(u => Facet(u.Facet.Deserialize<WallGeometryFacet>(JsonOptions)!, null, u.Reason, u.AreaM2)).ToList();
        var byId = document.Segments.SelectMany(s => s.Facets).ToDictionary(f => f.Id, StringComparer.Ordinal);
        var edges = ScanCreatedModel.Items(ScanCreatedModel.Report(root), "edges")
            .Select(e => Edge(e, byId))
            .OfType<ScanProposalEdge>()
            .ToList();
        var warnings = (root["quality"]?["checks"]?["warnings"] as JsonArray ?? [])
            .Select(ScanCreatedModel.Text).OfType<string>().ToList();
        var (width, height) = ScanModelEdits.Size(facets.Select(f => f.FrontMm));
        return new ScanModelProposal(
            scanId, jobId, modelId, width, height, ScanModelEdits.SuggestedAngle(document), facets, unsure, edges, warnings);
    }

    internal static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    internal static ScanProposalFacet Facet(WallGeometryFacet facet, string? name, string? reason, double? areaM2)
    {
        var e = facet.ExtentMm;
        return new ScanProposalFacet(
            facet.Id, name ?? reason ?? facet.Id, facet.MeasuredAngleDeg, facet.YawDeg,
            Math.Round(e?.Width ?? 0, 1), Math.Round(e?.Height ?? 0, 1), ScanModelEdits.Front(facet), reason, areaM2);
    }

    private static ScanProposalEdge? Edge(JsonObject edge, Dictionary<string, WallGeometryFacet> facets)
    {
        var id = ScanCreatedModel.Text(edge["facet"]);
        if (id is null || !facets.TryGetValue(id, out var facet) || facet.Origin is null)
        {
            return null;
        }

        double[] At(string key) => edge[key]!.AsArray().Select(x => ScanCreatedModel.Number(x) ?? 0).ToArray();
        var from = At("fromMm");
        var to = At("toMm");
        return new ScanProposalEdge(
            id, ScanModelEdits.FrontPoint(facet, from[0], from[1]), ScanModelEdits.FrontPoint(facet, to[0], to[1]),
            ScanCreatedModel.Text(edge["kind"])!, edge["sure"]!.GetValue<bool>(), ScanCreatedModel.Text(edge["neighbour"]));
    }
}
