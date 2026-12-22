// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// How far the scan's surface is from a photo's camera (<c>photos/&lt;name&gt;.dist</c>): a grid over the photo, one distance
/// per cell along the ray through its middle. The file is "BWD1", the columns and rows (uint16), then the cells row by row
/// (uint16, wall-model mm, 0 where the scan has no surface), all little-endian. Older pipelines do not write it.
/// </summary>
public sealed class ScanSurfaceDistances
{
    private const int HeaderBytes = 8;

    private readonly int columns;
    private readonly int rows;
    private readonly byte[] file;

    private ScanSurfaceDistances(int across, int down, byte[] bytes) => (columns, rows, file) = (across, down, bytes);

    /// <summary>The photo's distances, or null when the scan has none for it.</summary>
    /// <param name="folder">The pipeline's output.</param>
    /// <param name="photo">The photo's name.</param>
    /// <returns>The distances.</returns>
    public static ScanSurfaceDistances? Load(ScanPipelineFolder folder, string photo)
    {
        var path = Path.Combine(folder.Root, "photos", photo + ".dist");
        if (!File.Exists(path))
        {
            return null;
        }

        return Parse(File.ReadAllBytes(path)) ?? throw new UserFacingException($"The scan's surface distances for photo {photo} cannot be read.");
    }

    /// <summary>The distance at a place in the photo (0 to 1 from its top left corner), mm; null where the scan has no surface.</summary>
    /// <param name="x">Across.</param>
    /// <param name="y">Down.</param>
    /// <returns>The distance along the ray.</returns>
    public double? At(double x, double y)
    {
        if (!(x >= 0 && x <= 1 && y >= 0 && y <= 1))
        {
            return null;
        }

        var column = Math.Min((int)(x * columns), columns - 1);
        var row = Math.Min((int)(y * rows), rows - 1);
        var distance = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(HeaderBytes + (2 * ((row * columns) + column))));
        return distance == 0 ? null : distance;
    }

    internal static ScanSurfaceDistances? Parse(byte[] file)
    {
        if (file.Length < HeaderBytes || !file.AsSpan(0, 4).SequenceEqual("BWD1"u8))
        {
            return null;
        }

        int columns = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(4));
        int rows = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(6));
        return columns > 0 && rows > 0 && file.Length == HeaderBytes + (2L * columns * rows) ? new(columns, rows, file) : null;
    }
}
