// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>Writes the new file: one node, one mesh, one material, one picture, and nothing a phone added.</summary>
internal sealed class GlbWriter
{
    private const int Float = 5126;
    private const int UnsignedInt = 5125;

    private readonly MemoryStream bin = new();
    private readonly JsonArray views = [];
    private readonly JsonArray accessors = [];

    public static byte[] Write(GlbMesh mesh, byte[]? picture)
    {
        var writer = new GlbWriter();
        var attributes = new JsonObject { ["POSITION"] = writer.Positions(mesh.Positions) };
        if (mesh.HasNormals)
        {
            attributes["NORMAL"] = writer.Accessor<Vector3>(mesh.Normals, Float, "VEC3");
        }

        attributes["TEXCOORD_0"] = writer.Accessor<Vector2>(mesh.Uvs, Float, "VEC2");
        var indices = writer.Accessor<int>(mesh.Indices, UnsignedInt, "SCALAR");
        return writer.Finish(mesh, attributes, indices, picture);
    }

    private int Positions(List<Vector3> positions)
    {
        var index = Accessor<Vector3>(positions, Float, "VEC3");
        var min = positions.Aggregate(Vector3.Min);
        var max = positions.Aggregate(Vector3.Max);
        accessors[index]!["min"] = new JsonArray(min.X, min.Y, min.Z);
        accessors[index]!["max"] = new JsonArray(max.X, max.Y, max.Z);
        return index;
    }

    private int Accessor<T>(List<T> values, int component, string type)
        where T : unmanaged
    {
        var view = View(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(values)));
        accessors.Add(new JsonObject { ["bufferView"] = view, ["componentType"] = component, ["count"] = values.Count, ["type"] = type });
        return accessors.Count - 1;
    }

    private int View(ReadOnlySpan<byte> bytes)
    {
        views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = bin.Length, ["byteLength"] = bytes.Length });
        bin.Write(bytes);
        bin.Write(stackalloc byte[GlbContainer.Padded(bytes.Length) - bytes.Length]);
        return views.Count - 1;
    }

    private byte[] Finish(GlbMesh mesh, JsonObject attributes, int indices, byte[]? picture)
    {
        var pbr = new JsonObject { ["metallicFactor"] = 0, ["roughnessFactor"] = 0.8 };
        if (mesh.Color is { } c)
        {
            pbr["baseColorFactor"] = new JsonArray(c[0], c[1], c[2], c[3]);
        }

        var json = new JsonObject { ["asset"] = new JsonObject { ["version"] = "2.0" }, ["scene"] = 0 };
        if (picture is not null)
        {
            var view = View(picture);
            json["images"] = new JsonArray(new JsonObject { ["bufferView"] = view, ["mimeType"] = "image/jpeg" });
            json["textures"] = new JsonArray(new JsonObject { ["source"] = 0 });
            pbr["baseColorTexture"] = new JsonObject { ["index"] = 0 };
        }

        json["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(0) });
        json["nodes"] = new JsonArray(new JsonObject { ["mesh"] = 0 });
        var primitive = new JsonObject { ["attributes"] = attributes, ["indices"] = indices, ["material"] = 0 };
        json["meshes"] = new JsonArray(new JsonObject { ["primitives"] = new JsonArray(primitive) });
        json["materials"] = new JsonArray(new JsonObject { ["pbrMetallicRoughness"] = pbr, ["doubleSided"] = true });
        json["accessors"] = accessors;
        json["bufferViews"] = views;
        json["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = bin.Length });
        return GlbContainer.Write(json.ToJsonString(new JsonSerializerOptions()), bin.ToArray());
    }
}
