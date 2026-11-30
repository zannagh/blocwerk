// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.Json.Nodes;
using Blocwerk.Core.Geometry;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// EXPERIMENTAL. The web mesh of a geometry model imported from the scan pipeline: a glTF and its texture in the
/// capture store under names made from the model id (no table yet). On import the glTF gets a root node that places
/// the mesh in the 3D view's world (wall-geometry mm, z up) and its buffer and image point at the routes next to <see cref="GltfUrl"/>, so the
/// viewer loads it as it is.
/// </summary>
public static class ScanMeshFiles
{
    /// <summary>The glTF's stored name for <paramref name="modelId"/>.</summary>
    public static string GltfName(Guid modelId) => $"scan-mesh-{modelId:N}.gltf";

    /// <summary>The binary buffer's stored name for <paramref name="modelId"/>.</summary>
    public static string BufferName(Guid modelId) => $"scan-mesh-{modelId:N}.bin";

    /// <summary>The texture's stored name for <paramref name="modelId"/>.</summary>
    public static string TextureName(Guid modelId) => $"scan-mesh-{modelId:N}.jpg";

    /// <summary>The glTF route (served under the wall-media policy).</summary>
    public static string GltfUrl(Guid wallId, Guid modelId) => $"/api/walls/{wallId}/geometry/{modelId}/mesh";

    /// <summary>True when <paramref name="modelId"/> has a stored mesh.</summary>
    public static bool Exists(ICaptureFileStore files, Guid modelId) =>
        files.ResolvePhysicalPath(GltfName(modelId)) is { } path && File.Exists(path);

    /// <summary>
    /// Stores the pipeline's mesh for <paramref name="modelId"/>, placed on <paramref name="facet"/> (the facet the
    /// pipeline made it for: x along from aMin, y up from bMin, z out of the wall, in metres).
    /// </summary>
    public static async Task StoreAsync(
        ICaptureFileStore files, ScanPipelineFolder folder, Guid wallId, Guid modelId, WallGeometryFacet facet, CancellationToken ct)
    {
        var gltfPath = folder.MeshGltf() ?? throw new InvalidOperationException("The folder has no web mesh.");
        var texturePath = folder.MeshTexture() ?? throw new InvalidOperationException("The folder has no mesh texture.");
        var gltf = JsonNode.Parse(await File.ReadAllTextAsync(gltfPath, ct))!.AsObject();
        Place(gltf, PlacementMatrix(facet));
        foreach (var image in gltf["images"]?.AsArray() ?? [])
        {
            image!["uri"] = "mesh/texture";
        }

        await StoreBufferAsync(files, gltf, modelId, ct);
        await File.WriteAllTextAsync(Resolve(files, GltfName(modelId)), gltf.ToJsonString(), ct);
        File.Copy(texturePath, Resolve(files, TextureName(modelId)), overwrite: true);
    }

    /// <summary>Column-major 4×4 from the facet frame (metres) to the wall model's world (mm).</summary>
    public static double[] PlacementMatrix(WallGeometryFacet facet)
    {
        var o = facet.Origin ?? throw new InvalidOperationException($"Facet {facet.Id} has no origin.");
        var u = facet.U ?? throw new InvalidOperationException($"Facet {facet.Id} has no u axis.");
        var v = facet.V ?? throw new InvalidOperationException($"Facet {facet.Id} has no v axis.");
        var e = facet.ExtentMm ?? throw new InvalidOperationException($"Facet {facet.Id} has no extent.");
        double[] n = [(u[1] * v[2]) - (u[2] * v[1]), (u[2] * v[0]) - (u[0] * v[2]), (u[0] * v[1]) - (u[1] * v[0])];
        var len = Math.Sqrt((n[0] * n[0]) + (n[1] * n[1]) + (n[2] * n[2]));
        var t = new double[3];
        for (var i = 0; i < 3; i++)
        {
            n[i] /= len;
            t[i] = o[i] + (e.AMin * u[i]) + (e.BMin * v[i]);
        }

        return
        [
            1000 * u[0], 1000 * u[1], 1000 * u[2], 0,
            1000 * v[0], 1000 * v[1], 1000 * v[2], 0,
            1000 * n[0], 1000 * n[1], 1000 * n[2], 0,
            t[0], t[1], t[2], 1,
        ];
    }

    private static void Place(JsonObject gltf, double[] matrix)
    {
        var scene = gltf["scenes"]![gltf["scene"]?.GetValue<int>() ?? 0]!.AsObject();
        var nodes = gltf["nodes"]!.AsArray();
        var children = scene["nodes"]!.DeepClone();
        var root = new JsonObject
        {
            ["name"] = "wall-placement",
            ["children"] = children,
            ["matrix"] = new JsonArray(matrix.Select(x => (JsonNode)JsonValue.Create(Math.Round(x, 9))!).ToArray()),
        };
        nodes.Add(root);
        scene["nodes"] = new JsonArray(JsonValue.Create(nodes.Count - 1));
    }

    /// <summary>
    /// Moves the (single) embedded base64 buffer into its own file: the app's content security policy does not let
    /// the loader fetch <c>data:</c> URLs. URIs stay relative to the glTF route (<c>…/{modelId}/mesh</c>).
    /// </summary>
    private static async Task StoreBufferAsync(ICaptureFileStore files, JsonObject gltf, Guid modelId, CancellationToken ct)
    {
        var buffers = gltf["buffers"]?.AsArray() ?? [];
        if (buffers.Count != 1 || buffers[0]?["uri"]?.GetValue<string>() is not { } uri || !uri.StartsWith("data:", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The web mesh must have exactly one embedded buffer.");
        }

        var bytes = Convert.FromBase64String(uri[(uri.IndexOf(',', StringComparison.Ordinal) + 1)..]);
        await File.WriteAllBytesAsync(Resolve(files, BufferName(modelId)), bytes, ct);
        buffers[0]!["uri"] = "mesh/buffer";
    }

    private static string Resolve(ICaptureFileStore files, string name) =>
        files.ResolvePhysicalPath(name) ?? throw new InvalidOperationException(
            string.Create(CultureInfo.InvariantCulture, $"The capture store refused {name}."));
}
