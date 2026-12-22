// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>A small little-endian EXIF block with a place, and with wrong offsets or lengths on demand.</summary>
internal static class GpsTiff
{
    /// <summary>Where the latitude stands: behind the GPS block, and last.</summary>
    public const uint LatitudeAt = 80;

    private const uint FocalAt = 104;
    private const uint GpsAt = 50;

    /// <summary>The focal length's bytes, which must stay.</summary>
    public static readonly byte[] FocalLength = [.. U32(222), .. U32(100)];

    /// <summary>The latitude's bytes.</summary>
    /// <param name="degrees">The degrees.</param>
    /// <returns>Three fractions.</returns>
    public static byte[] Latitude(uint degrees) => [.. U32(degrees), .. U32(1), .. U32(8), .. U32(1), .. U32(3071), .. U32(100)];

    /// <summary>The block: orientation, focal length and the GPS block's place, then that block, the latitude and the focal length.</summary>
    /// <param name="degrees">The latitude's degrees.</param>
    /// <param name="gpsAt">Where the GPS block is said to be.</param>
    /// <param name="latitudeAt">Where the latitude is said to be.</param>
    /// <param name="fractions">How many fractions it is said to have.</param>
    /// <param name="type">The latitude's type; 5 is a fraction.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Build(uint degrees, uint gpsAt = GpsAt, uint latitudeAt = LatitudeAt, uint fractions = 3, ushort type = 5) =>
    [
        .. "II*\0"u8, .. U32(8),
        .. U16(3), .. Entry(0x0112, 3, 1, 1), .. Entry(0x920A, 5, 1, FocalAt), .. Entry(0x8825, 4, 1, gpsAt), .. U32(0),
        .. U16(2), .. Entry(1, 2, 2, 'N'), .. Entry(2, type, fractions, latitudeAt), .. U32(0),
        .. Latitude(degrees), .. FocalLength,
    ];

    /// <summary>A block that points at two GPS blocks, each with its own latitude.</summary>
    /// <param name="first">The first latitude's degrees.</param>
    /// <param name="second">The second's.</param>
    /// <returns>The bytes.</returns>
    public static byte[] WithTwoPlaces(uint first, uint second) =>
    [
        .. "II*\0"u8, .. U32(8),
        .. U16(2), .. Entry(0x8825, 4, 1, 38), .. Entry(0x8825, 4, 1, 56), .. U32(0),
        .. U16(1), .. Entry(2, 5, 3, 74), .. U32(0),
        .. U16(1), .. Entry(2, 5, 3, 98), .. U32(0),
        .. Latitude(first), .. Latitude(second),
    ];

    private static byte[] Entry(ushort tag, ushort type, uint count, uint value) => [.. U16(tag), .. U16(type), .. U32(count), .. U32(value)];

    private static byte[] U16(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }
}
