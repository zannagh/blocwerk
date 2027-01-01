// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>The one material a stored model has: one colour and at most one picture for all its parts.</summary>
internal static class GlbMaterial
{
    public static void Take(JsonElement root, JsonElement primitive, GlbMesh mesh)
    {
        if (!primitive.TryGetProperty("material", out var index)
            || !root.GetProperty("materials")[index.GetInt32()].TryGetProperty("pbrMetallicRoughness", out var pbr))
        {
            return;
        }

        if (mesh.Color is null && pbr.TryGetProperty("baseColorFactor", out var factor) && factor.GetArrayLength() == 4)
        {
            mesh.Color = [.. factor.EnumerateArray().Select(v => Math.Clamp(v.GetSingle(), 0f, 1f))];
        }

        if (!pbr.TryGetProperty("baseColorTexture", out var texture))
        {
            return;
        }

        if (texture.TryGetProperty("texCoord", out var set) && set.GetInt32() != 0)
        {
            throw GlbContainer.Refused();
        }

        var image = root.GetProperty("textures")[texture.GetProperty("index").GetInt32()].GetProperty("source").GetInt32();
        if (mesh.Image is { } other && other != image)
        {
            throw GlbContainer.Refused("The model may have only one picture on it.");
        }

        mesh.Image = image;
    }
}
