// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>A small made-up scan: one textured triangle, with whatever a test adds or breaks.</summary>
internal static class TestGlb
{
    public static byte[] Make(Action<JsonObject>? change = null, byte[]? texture = null, float size = 0.1f, int[]? indices = null)
    {
        var corners = indices ?? [0, 1, 2];
        var bin = new MemoryStream();
        var views = new JsonArray();
        byte[][] parts =
        [
            Bytes<float>([0, 0, 0, size, 0, 0, 0, size, 0]),
            Bytes<float>([0, 0, 1, 0, 0, 1, 0, 0, 1]),
            Bytes<float>([0, 0, 1, 0, 0, 1]),
            Bytes<int>(corners),
            texture ?? Jpeg(8, SKColors.Red),
        ];
        foreach (var part in parts)
        {
            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = bin.Length, ["byteLength"] = part.Length });
            bin.Write(part);
            while (bin.Length % 4 != 0)
            {
                bin.WriteByte(0);
            }
        }

        var json = Document(views, bin.Length, corners.Length);
        change?.Invoke(json);
        return Pack(json.ToJsonString(), bin.ToArray());
    }

    public static byte[] Pack(string json, byte[] bin)
    {
        var text = Encoding.UTF8.GetBytes(json);
        var padded = new byte[(text.Length + 3) / 4 * 4];
        Array.Fill(padded, (byte)' ');
        text.CopyTo(padded, 0);
        var glb = new byte[12 + 8 + padded.Length + 8 + bin.Length];
        var at = glb.AsSpan();
        Write(at, 0, 0x46546C67);
        Write(at, 4, 2);
        Write(at, 8, glb.Length);
        Write(at, 12, padded.Length);
        Write(at, 16, 0x4E4F534A);
        padded.CopyTo(at[20..]);
        Write(at, 20 + padded.Length, bin.Length);
        Write(at, 24 + padded.Length, 0x004E4942);
        bin.CopyTo(at[(28 + padded.Length)..]);
        return glb;
    }

    public static byte[] Jpeg(int edge, SKColor color)
    {
        using var bitmap = new SKBitmap(edge, edge);
        bitmap.Erase(color);
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Jpeg, 90).ToArray();
    }

    private static JsonObject Document(JsonArray views, long length, int corners) => new()
    {
        ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "SecretPhone 12" },
        ["scene"] = 0,
        ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(0) }),
        ["nodes"] = new JsonArray(new JsonObject { ["mesh"] = 0, ["name"] = "Somebody's kitchen" }),
        ["meshes"] = new JsonArray(new JsonObject
        {
            ["primitives"] = new JsonArray(new JsonObject
            {
                ["attributes"] = new JsonObject { ["POSITION"] = 0, ["NORMAL"] = 1, ["TEXCOORD_0"] = 2 },
                ["indices"] = 3,
                ["material"] = 0,
            }),
        }),
        ["materials"] = new JsonArray(new JsonObject
        {
            ["pbrMetallicRoughness"] = new JsonObject { ["baseColorTexture"] = new JsonObject { ["index"] = 0 } },
            ["extras"] = new JsonObject { ["where"] = "home" },
        }),
        ["textures"] = new JsonArray(new JsonObject { ["source"] = 0 }),
        ["images"] = new JsonArray(new JsonObject { ["bufferView"] = 4, ["mimeType"] = "image/jpeg" }),
        ["accessors"] = new JsonArray(
            Accessor(0, 5126, 3, "VEC3"), Accessor(1, 5126, 3, "VEC3"), Accessor(2, 5126, 3, "VEC2"), Accessor(3, 5125, corners, "SCALAR")),
        ["bufferViews"] = views,
        ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = length }),
    };

    private static void Write(Span<byte> to, int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(to[offset..], value);

    private static JsonObject Accessor(int view, int componentType, int count, string type) =>
        new() { ["bufferView"] = view, ["componentType"] = componentType, ["count"] = count, ["type"] = type };

    private static byte[] Bytes<T>(T[] values)
        where T : unmanaged => MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
}
