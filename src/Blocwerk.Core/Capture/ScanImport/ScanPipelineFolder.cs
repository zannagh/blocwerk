// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// EXPERIMENTAL. The output folder of the offline scan pipeline (zannagh/blocwerk-3d-generation, <c>scan-pipeline</c>):
/// <c>ortho/facet-&lt;id&gt;.jpg</c> per facet of the wall model it was given, at <see cref="MmPerPx"/>, with pixel
/// (x, y) at a = aMin + (x + ½)·g and b = bMax − (y + ½)·g; and the main facet's web mesh in <c>web/</c> (or
/// <c>mesh/</c>): <c>mesh.gltf.json</c> plus <c>mesh-texture.jpg</c>, in that facet's frame (metres, x along from
/// aMin, y up from bMin, z out of the wall).
/// </summary>
/// <param name="Root">The folder.</param>
public sealed record ScanPipelineFolder(string Root)
{
    /// <summary>The orthophotos' sampling.</summary>
    public const double MmPerPx = 0.5;

    /// <summary>The orthophoto of <paramref name="facetId"/>, or null when the pipeline wrote none.</summary>
    public string? FacetImage(string facetId)
    {
        var path = Path.Combine(Root, "ortho", $"facet-{facetId}.jpg");
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// The wall model the pipeline placed the scan in (<c>place/model.json</c>), with the angles it measured against the
    /// phone's gravity; null when it wrote none.
    /// </summary>
    public string? PlaceModel()
    {
        var path = Path.Combine(Root, "place", "model.json");
        return File.Exists(path) ? path : null;
    }

    /// <summary>The web mesh's glTF (JSON with an embedded buffer), or null.</summary>
    public string? MeshGltf() => FirstExisting("mesh.gltf.json");

    /// <summary>The web mesh's texture, or null.</summary>
    public string? MeshTexture() => FirstExisting("mesh-texture.jpg");

    /// <summary>Throws when <see cref="Root"/> is not a pipeline output folder.</summary>
    public void EnsureValid()
    {
        if (!Directory.Exists(Path.Combine(Root, "ortho")))
        {
            throw new InvalidOperationException($"{Root} has no ortho/ folder; is it a scan pipeline output?");
        }
    }

    private string? FirstExisting(string name)
    {
        foreach (var dir in new[] { "web", "mesh" })
        {
            var path = Path.Combine(Root, dir, name);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }
}
