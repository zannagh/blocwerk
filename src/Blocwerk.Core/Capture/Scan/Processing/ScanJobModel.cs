// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Blocwerk.Core.Geometry.Corrections;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>What the start check reads from the wall's model, the way the scan runner reads it.</summary>
/// <param name="HasSheets">The model lists marker sheets.</param>
/// <param name="Facets">The ids of its facets.</param>
/// <param name="MainFacets">The reference facet and those in its plane; null when the model does not say enough.</param>
internal sealed record ScanJobModel(bool HasSheets, IReadOnlySet<string> Facets, IReadOnlySet<string>? MainFacets)
{
    private const double CoplanarDeg = 2;
    private const double CoplanarMm = 30;

    public static ScanJobModel Read(string json)
    {
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            root = null;
        }

        var facets = root is null ? [] : GeometryJson.SegmentFacets(root).Select(sf => sf.Facet).ToList();
        return new ScanJobModel(
            root?["markers"] is JsonArray { Count: > 0 },
            facets.Select(f => GeometryJson.Text(f, "id")).OfType<string>().ToHashSet(),
            Main(facets, GeometryJson.Text(root?["world"], "referenceFacet")));
    }

    private static HashSet<string>? Main(List<JsonObject> facets, string? referenceId)
    {
        var reference = referenceId is null
            ? facets.FirstOrDefault()
            : facets.FirstOrDefault(f => GeometryJson.Text(f, "id") == referenceId);
        if (reference is null || Normal(reference) is not { } n || GeometryJson.Vec(reference["origin"]) is not { } origin)
        {
            return null;
        }

        var flat = Math.Cos(CoplanarDeg * Math.PI / 180);
        return facets
            .Where(f => Normal(f) is { } m && GeometryJson.Vec(f["origin"]) is { } o
                && Dot(m, n) > flat && Math.Abs(Dot([o[0] - origin[0], o[1] - origin[1], o[2] - origin[2]], n)) < CoplanarMm)
            .Select(f => GeometryJson.Text(f, "id"))
            .OfType<string>()
            .ToHashSet();
    }

    private static double[]? Normal(JsonObject facet) =>
        GeometryJson.Vec(facet["u"]) is { } u && GeometryJson.Vec(facet["v"]) is { } v
            ? [(u[1] * v[2]) - (u[2] * v[1]), (u[2] * v[0]) - (u[0] * v[2]), (u[0] * v[1]) - (u[1] * v[0])]
            : null;

    private static double Dot(double[] a, double[] b) => (a[0] * b[0]) + (a[1] * b[1]) + (a[2] * b[2]);
}
