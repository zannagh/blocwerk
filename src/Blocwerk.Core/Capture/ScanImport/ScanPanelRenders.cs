// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Geometry.Footprints;
using Blocwerk.Core.Geometry.View3D;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// EXPERIMENTAL. The pipeline's perspective renders of the wall (<c>panels/panels.json</c> plus
/// <c>panels/&lt;name&gt;.jpg</c>), the app's 2D panels for a scan update. <c>panels.json</c> is the GPU runner's panel-pose
/// format (<see cref="Runners.RunnerPanelPoses"/>) keyed by file stem, with <c>col</c> and <c>row</c> per panel:
/// <c>params</c> [f, cx, cy, k1, k2] px, <c>R</c> row-major, <c>t</c>, world→camera in wall-model mm (OpenCV axes).
/// </summary>
public static class ScanPanelRenders
{
    /// <summary>The folder's renders as panel sources, or null when it has none.</summary>
    public static IReadOnlyList<ScanPanelSource>? Load(ScanPipelineFolder folder, WallGeometryDocument doc)
    {
        var json = Path.Combine(folder.Root, "panels", "panels.json");
        if (!File.Exists(json))
        {
            return null;
        }

        using var parsed = JsonDocument.Parse(File.ReadAllText(json));
        var facets = doc.Segments.SelectMany(s => s.Facets)
            .Select(f => (Facet: f, Frame: FacetFrame.From(f)))
            .Where(f => f.Frame is not null && f.Facet.ExtentMm is not null)
            .ToList();
        var panels = new List<ScanPanelSource>();
        foreach (var panel in parsed.RootElement.GetProperty("panels").EnumerateObject())
        {
            var p = panel.Value;
            var image = Path.Combine(folder.Root, "panels", panel.Name + ".jpg");
            var camera = Camera(panel.Name, p);
            panels.Add(new ScanPanelSource(
                p.GetProperty("col").GetInt32(),
                p.GetProperty("row").GetInt32(),
                File.ReadAllBytes(image),
                (x, y) => Locate(camera, facets!, x * camera.Width, y * camera.Height)));
        }

        return panels.Count > 0 ? panels : null;
    }

    /// <summary>The facet the pixel's ray meets first, inside its extent.</summary>
    public static ScanPlanePoint? Locate(
        SolvedCamera camera, IReadOnlyList<(WallGeometryFacet Facet, FacetFrame? Frame)> facets, double px, double py)
    {
        var c = camera.Centre;
        ScanPlanePoint? best = null;
        var bestDistance = double.MaxValue;
        foreach (var (facet, frame) in facets)
        {
            if (camera.PixelToPlane(frame!, px, py) is not { } hit || !Inside(facet.ExtentMm!.Value, hit.A, hit.B))
            {
                continue;
            }

            var distance = 0.0;
            for (var i = 0; i < 3; i++)
            {
                var w = frame!.Origin[i] + (hit.A * frame.U[i]) + (hit.B * frame.V[i]) - c[i];
                distance += w * w;
            }

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = new ScanPlanePoint(facet.Id, hit.A, hit.B);
            }
        }

        return best;
    }

    private static bool Inside(PlaneRectMm e, double a, double b) => a >= e.AMin && a <= e.AMax && b >= e.BMin && b <= e.BMax;

    private static SolvedCamera Camera(string name, JsonElement p)
    {
        var k = p.GetProperty("params").EnumerateArray().Select(x => x.GetDouble()).ToArray();
        double[] intrinsics = [k[0], 0, k[1], 0, k[0], k[2], 0, 0, 1];
        double[] dist = [k.Length > 3 ? k[3] : 0, k.Length > 4 ? k[4] : 0, 0, 0];
        return new SolvedCamera(
            name,
            p.GetProperty("width").GetInt32(),
            p.GetProperty("height").GetInt32(),
            intrinsics,
            dist,
            p.GetProperty("R").EnumerateArray().Select(x => x.GetDouble()).ToArray(),
            p.GetProperty("t").EnumerateArray().Select(x => x.GetDouble()).ToArray());
    }
}
