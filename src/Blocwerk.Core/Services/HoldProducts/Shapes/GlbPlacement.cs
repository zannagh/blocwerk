// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;
using System.Text.Json;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>Where a node puts its mesh, from its matrix or its scale, turn and move.</summary>
internal static class GlbPlacement
{
    public static Matrix4x4 Of(JsonElement node)
    {
        if (Numbers(node, "matrix", 16) is { } m)
        {
            // glTF lists a matrix column by column, which is the row order System.Numerics wants.
            return new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);
        }

        var place = Matrix4x4.Identity;
        if (Numbers(node, "scale", 3) is { } s)
        {
            place *= Matrix4x4.CreateScale(s[0], s[1], s[2]);
        }

        if (Numbers(node, "rotation", 4) is { } r)
        {
            place *= Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(new Quaternion(r[0], r[1], r[2], r[3])));
        }

        if (Numbers(node, "translation", 3) is { } t)
        {
            place *= Matrix4x4.CreateTranslation(t[0], t[1], t[2]);
        }

        return place;
    }

    private static float[]? Numbers(JsonElement node, string name, int count)
    {
        if (!node.TryGetProperty(name, out var array))
        {
            return null;
        }

        var values = array.GetArrayLength() == count ? array.EnumerateArray().Select(v => v.GetSingle()).ToArray() : null;
        return values is not null && values.All(float.IsFinite) ? values : throw GlbContainer.Refused();
    }
}
