// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Numerics;

namespace Blocwerk.Core.Services.HoldProducts.Grips;

/// <summary>
/// A surface's paint as bytes: nine for each point, its place as three little-endian 16-bit counts of 0.1 mm and its
/// normal as three signed bytes of 1/127.
/// </summary>
internal static class GripPaint
{
    public const int BytesPerPoint = 9;

    public const int MaxPoints = 2000;

    /// <summary>The metres of one step of a coordinate.</summary>
    private const float Step = 0.0001f;

    /// <summary>The points, or null when these bytes are no paint.</summary>
    public static PaintPoint[]? Points(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0 || data.Length % BytesPerPoint != 0 || data.Length / BytesPerPoint > MaxPoints)
        {
            return null;
        }

        var points = new PaintPoint[data.Length / BytesPerPoint];
        for (var i = 0; i < points.Length; i++)
        {
            var point = data.Slice(i * BytesPerPoint, BytesPerPoint);
            if (point[6] == 0 && point[7] == 0 && point[8] == 0)
            {
                return null;
            }

            var normal = new Vector3((sbyte)point[6], (sbyte)point[7], (sbyte)point[8]);
            points[i] = new PaintPoint(
                new Vector3(Read(point, 0), Read(point, 2), Read(point, 4)) * Step, Vector3.Normalize(normal));
        }

        return points;
    }

    private static short Read(ReadOnlySpan<byte> point, int at) => BinaryPrimitives.ReadInt16LittleEndian(point[at..]);
}
