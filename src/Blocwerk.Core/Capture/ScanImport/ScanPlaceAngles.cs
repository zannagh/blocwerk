// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Blocwerk.Core.Geometry;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// EXPERIMENTAL. The angles the scan pipeline measured (<c>place/model.json</c>): each segment's and facet's tilt and yaw
/// against "up" from the phone's motion sensor (<c>world.gravitySource</c> = <c>device</c>), carried into an imported
/// version. Only the angles and where "up" came from are taken; the copied model keeps its own frame and cameras.
/// </summary>
public static class ScanPlaceAngles
{
    /// <summary>The pipeline's placed model; null when it wrote none.</summary>
    /// <param name="folder">The pipeline's output.</param>
    /// <returns>The document, or null.</returns>
    /// <exception cref="InvalidOperationException">The file is there but cannot be read.</exception>
    public static WallGeometryDocument? Load(ScanPipelineFolder folder)
    {
        if (folder.PlaceModel() is not { } path)
        {
            return null;
        }

        try
        {
            return WallGeometryDocument.Parse(Unwrap(File.ReadAllText(path)));
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("place/model.json cannot be read.", ex);
        }
    }

    /// <summary>
    /// <paramref name="modelJson"/> with the measured angles of <paramref name="place"/>: per segment (by index) and facet
    /// (by id) the measured tilt and yaw, and the world's gravity source and whether it is known.
    /// </summary>
    /// <param name="modelJson">The model copied from the source wall.</param>
    /// <param name="place">The pipeline's placed model.</param>
    /// <returns>The patched JSON.</returns>
    public static string Patch(string modelJson, WallGeometryDocument place)
    {
        var root = JsonNode.Parse(modelJson)!.AsObject();
        var world = root["world"] as JsonObject ?? new JsonObject();
        root["world"] = world;
        world["gravitySource"] = place.World?.GravitySource;
        world["gravityKnown"] = place.World?.GravityKnown;
        var segments = place.Segments.ToDictionary(s => s.Index);
        var facets = place.Segments.SelectMany(s => s.Facets).ToDictionary(f => f.Id, StringComparer.Ordinal);
        foreach (var segment in (root["segments"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (segment["index"]?.GetValue<int>() is { } index && segments.TryGetValue(index, out var measured))
            {
                segment["measuredAngleDeg"] = measured.MeasuredAngleDeg;
                segment["angleIsGravityReference"] = measured.AngleIsGravityReference;
                segment["declaredVsMeasuredDeg"] = measured.DeclaredVsMeasuredDeg;
            }

            foreach (var facet in (segment["facets"] as JsonArray ?? []).OfType<JsonObject>())
            {
                if (facet["id"]?.GetValue<string>() is { } id && facets.TryGetValue(id, out var own))
                {
                    facet["measuredAngleDeg"] = own.MeasuredAngleDeg;
                    facet["yawDeg"] = own.YawDeg;
                }
            }
        }

        return root.ToJsonString();
    }

    /// <summary>The model JSON itself, also when the file holds it as an exported row (<c>{"Json": "…"}</c>).</summary>
    private static string Unwrap(string text) =>
        JsonNode.Parse(text) is JsonObject { Count: 1 } row && row["Json"] is JsonValue inner && inner.TryGetValue<string>(out var json)
            ? json
            : text;
}
