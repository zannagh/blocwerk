// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>Erases the GPS block of every EXIF (TIFF) block in a file, in place; the other EXIF tags stay.</summary>
internal static class ExifGpsEraser
{
    private const ushort TagGpsIfd = 0x8825;
    private const int EntryBytes = 12;

    /// <summary>The most entries a block may list; more means the bytes are not one.</summary>
    private const int MaxEntries = 512;

    /// <summary>
    /// Goes through every TIFF header in the file, wherever it is: a photo can carry more pictures, each with its own block.
    /// Bytes that look like a header by chance (compressed picture data) are left alone, unless EXIF's own mark stands before
    /// them or they do point at a GPS block.
    /// </summary>
    public static PhotoPlaceResult Erase(byte[] file)
    {
        var little = Erase(file, "II*\0"u8, little: true);
        var big = Erase(file, "MM\0*"u8, little: false);
        return little > big ? little : big;
    }

    /// <summary>Whether <paramref name="tiff"/>, the photo's own EXIF block, can be read and has no GPS entries.</summary>
    public static bool IsClean(ReadOnlySpan<byte> tiff)
    {
        var little = tiff.StartsWith("II*\0"u8);
        if (!little && !tiff.StartsWith("MM\0*"u8))
        {
            return false;
        }

        return Entries(tiff, U32(tiff, 4, little), little) is { } ifd0
               && (GpsPointer(tiff, ifd0, little) is not { } gps || Entries(tiff, gps, little) is { Count: 0 });
    }

    private static PhotoPlaceResult Erase(byte[] file, ReadOnlySpan<byte> header, bool little)
    {
        var result = PhotoPlaceResult.Clean;
        for (var at = Next(file, header, 0); at >= 0; at = Next(file, header, at + 1))
        {
            var one = EraseTiff(file.AsSpan(at), little, marked: file.AsSpan(0, at).EndsWith("Exif\0\0"u8));
            result = one > result ? one : result;
        }

        return result;
    }

    private static PhotoPlaceResult EraseTiff(Span<byte> tiff, bool little, bool marked)
    {
        if (Entries(tiff, U32(tiff, 4, little), little) is not { } ifd0)
        {
            return marked ? PhotoPlaceResult.Unreadable : PhotoPlaceResult.Clean;
        }

        if (GpsPointer(tiff, ifd0, little) is not { } pointer)
        {
            return PhotoPlaceResult.Clean;
        }

        return Entries(tiff, pointer, little) is { } gps ? EraseBlock(tiff, gps, little) : PhotoPlaceResult.Unreadable;
    }

    /// <summary>Clears the block's values, wherever they are, then the block: it stays, with no entries.</summary>
    private static PhotoPlaceResult EraseBlock(Span<byte> tiff, (int First, int Count) block, bool little)
    {
        var fits = true;
        for (var i = 0; i < block.Count; i++)
        {
            var entry = block.First + (i * EntryBytes);
            var bytes = U32(tiff, entry + 4, little) * TypeBytes(U16(tiff, entry + 2, little));
            var value = U32(tiff, entry + 8, little);
            if (bytes > 4 && value + bytes <= tiff.Length)
            {
                tiff.Slice((int)value, (int)bytes).Clear();
            }
            else if (bytes > 4)
            {
                fits = false;
            }
        }

        tiff.Slice(block.First - 2, 2 + (block.Count * EntryBytes)).Clear();
        return !fits ? PhotoPlaceResult.Unreadable : block.Count > 0 ? PhotoPlaceResult.Erased : PhotoPlaceResult.Clean;
    }

    private static long? GpsPointer(ReadOnlySpan<byte> tiff, (int First, int Count) ifd0, bool little)
    {
        for (var i = 0; i < ifd0.Count; i++)
        {
            var entry = ifd0.First + (i * EntryBytes);
            if (U16(tiff, entry, little) == TagGpsIfd)
            {
                return U32(tiff, entry + 8, little);
            }
        }

        return null;
    }

    /// <summary>The first entry and the count of the block at <paramref name="offset"/>; null when no block fits there.</summary>
    private static (int First, int Count)? Entries(ReadOnlySpan<byte> tiff, long offset, bool little)
    {
        if (offset < 8 || offset + 2 > tiff.Length)
        {
            return null;
        }

        var count = U16(tiff, (int)offset, little);
        return count <= MaxEntries && offset + 2 + (count * EntryBytes) <= tiff.Length ? ((int)offset + 2, count) : null;
    }

    private static int Next(byte[] file, ReadOnlySpan<byte> what, int from)
    {
        var at = file.AsSpan(from).IndexOf(what);
        return at < 0 ? -1 : from + at;
    }

    private static long TypeBytes(ushort type) => type switch
    {
        3 or 8 => 2,
        4 or 9 or 11 or 13 => 4,
        5 or 10 or 12 => 8,
        _ => 1,
    };

    private static ushort U16(ReadOnlySpan<byte> tiff, int at, bool little) => little
        ? BinaryPrimitives.ReadUInt16LittleEndian(tiff[at..])
        : BinaryPrimitives.ReadUInt16BigEndian(tiff[at..]);

    private static long U32(ReadOnlySpan<byte> tiff, int at, bool little) => at + 4 > tiff.Length ? 0
        : little ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[at..]) : BinaryPrimitives.ReadUInt32BigEndian(tiff[at..]);
}
