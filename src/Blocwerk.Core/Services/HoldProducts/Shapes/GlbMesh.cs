// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>All triangles of a model as one: what is stored.</summary>
internal sealed class GlbMesh
{
    public List<Vector3> Positions { get; } = [];

    public List<Vector3> Normals { get; } = [];

    public List<Vector2> Uvs { get; } = [];

    public List<int> Indices { get; } = [];

    /// <summary>The one texture's image, or null for none.</summary>
    public int? Image { get; set; }

    /// <summary>The one material's colour, red, green, blue and alpha.</summary>
    public float[]? Color { get; set; }

    /// <summary>False once a part came without normals: then none are stored.</summary>
    public bool HasNormals { get; set; } = true;
}
