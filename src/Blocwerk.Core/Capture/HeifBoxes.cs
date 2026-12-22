// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text;

namespace Blocwerk.Core.Capture;

/// <summary>Lists the boxes that stand one behind the other in a part of a HEIC file.</summary>
internal static class HeifBoxes
{
    /// <summary>More than any photo has; it keeps a hostile file from spinning.</summary>
    private const int MaxBoxes = 4096;

    /// <summary>The boxes of a part that holds nothing else.</summary>
    /// <param name="file">The file.</param>
    /// <param name="from">Where the first one starts.</param>
    /// <param name="end">Where the part ends.</param>
    /// <returns>The boxes.</returns>
    /// <exception cref="InvalidDataException">They do not fill the part exactly: a length is wrong.</exception>
    public static List<HeifNamedBox> Whole(byte[] file, int from, int end)
    {
        List<HeifNamedBox> boxes = [];
        var pos = from;
        while (pos < end)
        {
            if (pos > end - 8 || boxes.Count == MaxBoxes)
            {
                throw Broken();
            }

            long size = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(pos));
            var header = size == 1 ? 16 : 8;
            if (size == 1 && pos <= end - 16)
            {
                size = (long)Math.Min(BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan(pos + 8)), long.MaxValue);
            }
            else if (size == 0)
            {
                size = end - pos;
            }

            if (size < header || size > end - pos)
            {
                throw Broken();
            }

            boxes.Add(new(Encoding.Latin1.GetString(file, pos + 4, 4), pos, pos + header, pos + (int)size));
            pos += (int)size;
        }

        return boxes;
    }

    private static InvalidDataException Broken() => new("The HEIC file's boxes do not fit into each other.");
}
