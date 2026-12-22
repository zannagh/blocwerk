// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Geometry.Footprints;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// EXPERIMENTAL. The photos taken with a scan and the cameras the pipeline found for them (<c>photos/photos.json</c>:
/// x_cam = R X + t in scan world metres; <c>ortho/facets-world.json</c>: model metres to scan world), as update panels.
/// </summary>
public static class ScanPhotoPanels
{
    /// <summary>The photos as update panels.</summary>
    /// <param name="folder">The pipeline's output.</param>
    /// <param name="doc">The wall model the scan was processed with.</param>
    /// <param name="positions">Photo name to its panel position.</param>
    /// <returns>The panels.</returns>
    public static List<BigUpdatePhoto> Load(ScanPipelineFolder folder, WallGeometryDocument doc, IReadOnlyDictionary<string, (int Col, int Row)> positions)
    {
        using var photos = Read(Path.Combine(folder.Root, "photos", "photos.json"));
        using var world = Read(Path.Combine(folder.Root, "ortho", "facets-world.json"));
        var m = world.RootElement.GetProperty("model_to_world").EnumerateArray().SelectMany(r => r.EnumerateArray()).Select(v => v.GetDouble()).ToArray();
        var facets = doc.Segments.SelectMany(s => s.Facets)
            .Select(f => (Facet: f, Frame: FacetFrame.From(f)))
            .Where(f => f.Frame is not null && f.Facet.ExtentMm is not null)
            .ToList();
        return positions.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p =>
        {
            if (!photos.RootElement.GetProperty("photos").TryGetProperty(p.Key, out var photo))
            {
                throw new UserFacingException($"The scan has no camera for photo {p.Key}.");
            }

            var camera = Camera(p.Key, photo.GetProperty("camera"), m);
            var image = File.ReadAllBytes(Path.Combine(folder.Root, "photos", p.Key + ".jpg"));
            var surface = ScanSurfaceDistances.Load(folder, p.Key);
            return new BigUpdatePhoto(
                image, "image/jpeg", p.Value.Col, p.Value.Row,
                (x, y) => ScanPanelRenders.Locate(camera, facets, x * camera.Width, y * camera.Height, surface));
        }).ToList();
    }

    /// <summary>
    /// The photo's camera in the wall model's frame, mm (the model is <paramref name="m"/> away from the scan world). A placement
    /// that changes the size gives the same picture with camera space divided by it, so the camera's turn stays a turn.
    /// </summary>
    internal static SolvedCamera Camera(string name, JsonElement c, double[] m)
    {
        var r = c.GetProperty("R").EnumerateArray().Select(v => v.GetDouble()).ToArray();
        var t = c.GetProperty("t").EnumerateArray().Select(v => v.GetDouble()).ToArray();
        var size = Size(m);
        var rotation = new double[9];
        var translation = new double[3];
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                rotation[(i * 3) + j] = ((r[i * 3] * m[j]) + (r[(i * 3) + 1] * m[4 + j]) + (r[(i * 3) + 2] * m[8 + j])) / size;
            }

            translation[i] = 1000 * ((r[i * 3] * m[3]) + (r[(i * 3) + 1] * m[7]) + (r[(i * 3) + 2] * m[11]) + t[i]) / size;
        }

        double Value(string key) => c.GetProperty(key).GetDouble();
        var f = Value("f");
        return new SolvedCamera(
            name, c.GetProperty("width").GetInt32(), c.GetProperty("height").GetInt32(),
            [f, 0, Value("cx"), 0, f, Value("cy"), 0, 0, 1], [Value("k1"), Value("k2"), 0, 0], rotation, translation);
    }

    // Scan over model: the cube root of the placement's determinant.
    private static double Size(double[] m)
    {
        var volume = (m[0] * ((m[5] * m[10]) - (m[6] * m[9]))) - (m[1] * ((m[4] * m[10]) - (m[6] * m[8]))) + (m[2] * ((m[4] * m[9]) - (m[5] * m[8])));
        return volume > 0 ? Math.Cbrt(volume) : throw new UserFacingException("The scan's placement on the wall model cannot be used.");
    }

    private static JsonDocument Read(string path) =>
        File.Exists(path) ? JsonDocument.Parse(File.ReadAllText(path)) : throw new UserFacingException("The scan has no photos with cameras.");
}
