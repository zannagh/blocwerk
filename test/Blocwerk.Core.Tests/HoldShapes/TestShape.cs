// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.HoldProducts.Grips;
using Blocwerk.Core.Services.HoldProducts.Shapes;
using SkiaSharp;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>
/// A made-up hold of 100 × 60 mm: a lopsided bump out of the wall, so that a shifted or turned copy is not where it was;
/// and the paint on its top.
/// </summary>
internal static class TestShape
{
    /// <param name="move">Moves every point of the surface.</param>
    /// <param name="cells">How finely it is triangulated: another number is the same shape cut again.</param>
    public static GlbMesh Mesh(Matrix4x4? move = null, int cells = 20, Func<float, float, float>? height = null)
    {
        var mesh = new GlbMesh();
        for (var j = 0; j <= cells; j++)
        {
            for (var i = 0; i <= cells; i++)
            {
                var (x, y) = ((0.1f * i / cells) - 0.05f, (0.06f * j / cells) - 0.03f);
                mesh.Positions.Add(Vector3.Transform(new Vector3(x, y, (height ?? Height)(x, y)), move ?? Matrix4x4.Identity));
                mesh.Normals.Add(Vector3.UnitZ);
                mesh.Uvs.Add(new Vector2((float)i / cells, (float)j / cells));
            }
        }

        for (var j = 0; j < cells; j++)
        {
            for (var i = 0; i < cells; i++)
            {
                var at = (j * (cells + 1)) + i;
                mesh.Indices.AddRange([at, at + 1, at + cells + 1, at + 1, at + cells + 2, at + cells + 1]);
            }
        }

        return mesh;
    }

    public static byte[] Glb(Matrix4x4? move = null, int cells = 20, SKColor? color = null) =>
        GlbWriter.Write(Mesh(move, cells), TestGlb.Jpeg(8, color ?? SKColors.Red));

    /// <summary>Points 3 mm apart on the surface, right of the middle.</summary>
    public static List<Vector3> Painted()
    {
        var points = new List<Vector3>();
        for (var x = 0.0f; x <= 0.03f; x += 0.003f)
        {
            for (var y = -0.012f; y <= 0.012f; y += 0.003f)
            {
                points.Add(new Vector3(x, y, Height(x, y)));
            }
        }

        return points;
    }

    /// <summary>The points with the way the surface (or <paramref name="height"/>) faces at each.</summary>
    public static PaintPoint[] Points(IReadOnlyList<Vector3> points, Func<float, float, float>? height = null) =>
        [.. points.Select(p => new PaintPoint(p, Normal(p.X, p.Y, height ?? Height)))];

    public static byte[] Paint(IReadOnlyList<Vector3> points)
    {
        var data = new byte[points.Count * 9];
        for (var n = 0; n < points.Count; n++)
        {
            var at = data.AsSpan(n * 9, 9);
            BinaryPrimitives.WriteInt16LittleEndian(at, (short)MathF.Round(points[n].X * 10000));
            BinaryPrimitives.WriteInt16LittleEndian(at[2..], (short)MathF.Round(points[n].Y * 10000));
            BinaryPrimitives.WriteInt16LittleEndian(at[4..], (short)MathF.Round(points[n].Z * 10000));
            var normal = Normal(points[n].X, points[n].Y, Height) * 127;
            (at[6], at[7], at[8]) = ((byte)(sbyte)normal.X, (byte)(sbyte)normal.Y, (byte)(sbyte)normal.Z);
        }

        return data;
    }

    /// <summary>One grip on one painted surface.</summary>
    public static List<ShapeGrip> Grips(byte[] paint, HoldForHand hand = HoldForHand.Left) =>
        [new ShapeGrip(0, -1, 0, hand, [new GripSurface(0.015, 0, 0.02, Convert.ToHexStringLower(SHA256.HashData(paint)))])];

    private static Vector3 Normal(float x, float y, Func<float, float, float> height)
    {
        const float Step = 0.0002f;
        var across = (height(x + Step, y) - height(x - Step, y)) / (2 * Step);
        var up = (height(x, y + Step) - height(x, y - Step)) / (2 * Step);
        return Vector3.Normalize(new Vector3(-across, -up, 1));
    }

    private static float Height(float x, float y) =>
        0.015f + (0.2f * x) + (0.15f * y) + (2f * x * x) + (0.012f * MathF.Exp(-(((x - 0.02f) * (x - 0.02f)) + (y * y)) / 0.0002f));
}
