// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;

namespace Blocwerk.Browser.Seed;

/// <summary>A made-up hold: a flattened, lumpy half ball with a picture on it, as a binary glTF.</summary>
internal static class SeedShapeFile
{
    private const int Around = 32;
    private const int Up = 12;

    public static byte[] Make()
    {
        var points = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<int>();
        for (var up = 0; up <= Up; up++)
        {
            for (var around = 0; around <= Around; around++)
            {
                var a = MathF.Tau * around / Around;
                var b = MathF.PI / 2 * up / Up;
                var radius = 0.08f * (1 + (0.15f * MathF.Sin(3 * a)));
                points.Add(new Vector3(radius * MathF.Cos(a) * MathF.Cos(b), 0.6f * radius * MathF.Sin(a) * MathF.Cos(b), 0.05f * MathF.Sin(b)));
                uvs.Add(new Vector2((float)around / Around, (float)up / Up));
            }
        }

        for (var up = 0; up < Up; up++)
        {
            for (var around = 0; around < Around; around++)
            {
                var at = (up * (Around + 1)) + around;
                indices.AddRange([at, at + 1, at + Around + 1, at + 1, at + Around + 2, at + Around + 1]);
            }
        }

        return Pack([
            MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(points)).ToArray(),
            MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(uvs)).ToArray(),
            MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(indices)).ToArray(),
            Picture(),
        ], points.Count, indices.Count);
    }

    private static byte[] Picture()
    {
        using var bitmap = new SKBitmap(64, 64);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.OrangeRed);
            using var paint = new SKPaint { Color = SKColors.Gold };
            canvas.DrawRect(0, 0, 32, 64, paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Jpeg, 90).ToArray();
    }

    private static byte[] Pack(byte[][] parts, int points, int indices)
    {
        var bin = new MemoryStream();
        var views = new List<string>();
        foreach (var part in parts)
        {
            views.Add(string.Create(CultureInfo.InvariantCulture, $"{{\"buffer\":0,\"byteOffset\":{bin.Length},\"byteLength\":{part.Length}}}"));
            bin.Write(part);
            bin.Write(new byte[(4 - (part.Length % 4)) % 4]);
        }

        var json = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0}],"
            + "\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0,\"TEXCOORD_0\":1},\"indices\":2,\"material\":0}]}],"
            + "\"materials\":[{\"pbrMetallicRoughness\":{\"baseColorTexture\":{\"index\":0}}}],\"textures\":[{\"source\":0}],"
            + "\"images\":[{\"bufferView\":3,\"mimeType\":\"image/jpeg\"}],\"accessors\":["
            + $"{{\"bufferView\":0,\"componentType\":5126,\"count\":{points},\"type\":\"VEC3\"}},"
            + $"{{\"bufferView\":1,\"componentType\":5126,\"count\":{points},\"type\":\"VEC2\"}},"
            + $"{{\"bufferView\":2,\"componentType\":5125,\"count\":{indices},\"type\":\"SCALAR\"}}],"
            + $"\"bufferViews\":[{string.Join(',', views)}],\"buffers\":[{{\"byteLength\":{bin.Length}}}]}}";
        var text = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        var glb = new MemoryStream();
        using var writer = new BinaryWriter(glb);
        foreach (var value in new[] { 0x46546C67, 2, 28 + text.Length + (int)bin.Length, text.Length, 0x4E4F534A })
        {
            writer.Write(value);
        }

        writer.Write(text);
        writer.Write((int)bin.Length);
        writer.Write(0x004E4942);
        writer.Write(bin.ToArray());
        return glb.ToArray();
    }
}
