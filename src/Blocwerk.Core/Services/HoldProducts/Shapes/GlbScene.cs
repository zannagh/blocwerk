// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;
using System.Text.Json;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>Walks the model's scene and gathers every triangle into one mesh, each at the place its node gives it.</summary>
internal sealed class GlbScene(JsonElement root, GlbAccessors accessors, CancellationToken ct)
{
    private readonly HashSet<int> visited = [];
    private readonly GlbMesh mesh = new();
    private int parts;

    public GlbMesh Read()
    {
        var scene = root.TryGetProperty("scene", out var s) ? s.GetInt32() : 0;
        foreach (var node in root.GetProperty("scenes")[scene].GetProperty("nodes").EnumerateArray())
        {
            Node(node.GetInt32(), Matrix4x4.Identity);
        }

        return mesh.Indices.Count > 0 ? mesh : throw GlbContainer.Refused("The model has no surface.");
    }

    // A glTF scene is a tree: a node met twice is a circle or a copy, and neither is taken.
    private void Node(int index, Matrix4x4 parent)
    {
        if (!visited.Add(index) || visited.Count > GlbLimits.MaxNodes)
        {
            throw GlbContainer.Refused();
        }

        var node = root.GetProperty("nodes")[index];
        var place = GlbPlacement.Of(node) * parent;
        if (node.TryGetProperty("mesh", out var m))
        {
            foreach (var primitive in root.GetProperty("meshes")[m.GetInt32()].GetProperty("primitives").EnumerateArray())
            {
                Primitive(primitive, place);
            }
        }

        if (node.TryGetProperty("children", out var children))
        {
            foreach (var child in children.EnumerateArray())
            {
                Node(child.GetInt32(), place);
            }
        }
    }

    private void Primitive(JsonElement primitive, Matrix4x4 place)
    {
        ct.ThrowIfCancellationRequested();
        if (++parts > GlbLimits.MaxParts)
        {
            throw GlbContainer.Refused("The model is made of too many parts.");
        }

        if (primitive.TryGetProperty("mode", out var mode) && mode.GetInt32() != 4)
        {
            throw GlbContainer.Refused("The model may only be made of triangles.");
        }

        var attributes = primitive.GetProperty("attributes");
        var position = attributes.GetProperty("POSITION").GetInt32();
        var points = accessors.Count(position);
        var corners = primitive.TryGetProperty("indices", out var i) ? i.GetInt32() : (int?)null;
        var count = corners is { } c ? accessors.Count(c) : points;
        if (mesh.Positions.Count + points > GlbLimits.MaxVertices || mesh.Indices.Count + count > GlbLimits.MaxIndices)
        {
            throw GlbContainer.Refused("The model has too many points. Export a simpler one.");
        }

        // Half a triangle: the file is broken.
        if (count % 3 != 0)
        {
            throw GlbContainer.Refused();
        }

        // Before any number is read: an attribute has one entry per point.
        if (new[] { "TEXCOORD_0", "NORMAL" }.Any(n => attributes.TryGetProperty(n, out var a) && accessors.Count(a.GetInt32()) != points))
        {
            throw GlbContainer.Refused();
        }

        var first = mesh.Positions.Count;
        var indices = corners is { } a ? accessors.Indices(a, points) : [.. Enumerable.Range(0, points)];
        mesh.Indices.AddRange(indices.Select(n => first + n));
        Points(attributes, position, points, place);
        GlbMaterial.Take(root, primitive, mesh);
    }

    private void Points(JsonElement attributes, int position, int points, Matrix4x4 place)
    {
        var xyz = accessors.Floats(position, "VEC3", 3);
        for (var n = 0; n < points; n++)
        {
            var point = Vector3.Transform(new Vector3(xyz[3 * n], xyz[(3 * n) + 1], xyz[(3 * n) + 2]), place);
            mesh.Positions.Add(float.IsFinite(point.LengthSquared()) ? point : throw GlbContainer.Refused("The model is far too large."));
        }

        var uv = attributes.TryGetProperty("TEXCOORD_0", out var t) ? accessors.Floats(t.GetInt32(), "VEC2", 2) : null;
        for (var n = 0; n < points; n++)
        {
            mesh.Uvs.Add(uv is not null ? new Vector2(uv[2 * n], uv[(2 * n) + 1]) : Vector2.Zero);
        }

        var normals = attributes.TryGetProperty("NORMAL", out var nr) ? accessors.Floats(nr.GetInt32(), "VEC3", 3) : null;
        if (normals is null || !Matrix4x4.Invert(place, out var inverse))
        {
            mesh.HasNormals = false;
            return;
        }

        var turn = Matrix4x4.Transpose(inverse);
        for (var n = 0; n < points; n++)
        {
            var normal = Vector3.TransformNormal(new Vector3(normals[3 * n], normals[(3 * n) + 1], normals[(3 * n) + 2]), turn);
            var length = normal.Length();
            mesh.Normals.Add(length > 0 && float.IsFinite(length) ? normal / length : Vector3.UnitZ);
        }
    }
}
