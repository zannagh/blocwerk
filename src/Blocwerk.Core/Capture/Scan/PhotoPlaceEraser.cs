// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Erases where a scan's photo (HEIC or JPEG) was taken, in place: the file keeps its size, its pixels and the camera's EXIF
/// (the pipeline needs the lens). <see cref="StoredPhotoSanitizer"/> cannot do this: it knows no HEIC, drops the lens and
/// changes the size, which a scan's manifest fixes. Erased are the GPS block of every EXIF block in the file (a photo can
/// carry more pictures, each with its own), every XMP packet, and a JPEG's comments and other text segments.
/// </summary>
public static class PhotoPlaceEraser
{
    private const ushort TagGpsIfd = 0x8825;
    private const int EntryBytes = 12;

    /// <summary>The most entries a block may list; more means the bytes only look like one.</summary>
    private const int MaxEntries = 512;

    /// <summary>Erases the place from <paramref name="file"/>; a second run changes nothing.</summary>
    /// <param name="file">The photo's bytes, changed in place.</param>
    /// <returns>Whether anything was erased.</returns>
    public static bool Erase(byte[] file)
    {
        var erased = EraseGps(file, "II*\0"u8, little: true);
        erased |= EraseGps(file, "MM\0*"u8, little: false);
        erased |= EraseXmp(file);
        return erased | EraseJpegText(file);
    }

    /// <summary>Every TIFF header in the file whose first block points at a GPS block.</summary>
    private static bool EraseGps(byte[] file, ReadOnlySpan<byte> header, bool little)
    {
        var erased = false;
        for (var at = Next(file, header, 0); at >= 0; at = Next(file, header, at + 1))
        {
            var tiff = file.AsSpan(at);
            if (GpsOffset(tiff, little) is { } gps)
            {
                erased |= EraseBlock(tiff, gps, little);
            }
        }

        return erased;
    }

    private static int? GpsOffset(ReadOnlySpan<byte> tiff, bool little)
    {
        if (Entries(tiff, U32(tiff, 4, little), little) is not { } ifd0)
        {
            return null;
        }

        for (var i = 0; i < ifd0.Count; i++)
        {
            var entry = ifd0.First + (i * EntryBytes);
            if (U16(tiff, entry, little) == TagGpsIfd)
            {
                return Entries(tiff, U32(tiff, entry + 8, little), little) is { } gps ? gps.First - 2 : null;
            }
        }

        return null;
    }

    /// <summary>Clears the block's values, wherever they are, then the block: it stays, with no entries.</summary>
    private static bool EraseBlock(Span<byte> tiff, int block, bool little)
    {
        var count = U16(tiff, block, little);
        for (var i = 0; i < count; i++)
        {
            var entry = block + 2 + (i * EntryBytes);
            var bytes = U32(tiff, entry + 4, little) * TypeBytes(U16(tiff, entry + 2, little));
            var value = U32(tiff, entry + 8, little);
            if (bytes > 4 && value + bytes <= tiff.Length)
            {
                tiff.Slice((int)value, (int)bytes).Clear();
            }
        }

        tiff.Slice(block, 2 + (count * EntryBytes)).Clear();
        return count > 0;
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

    /// <summary>XMP names places too. The packet becomes spaces, which is an empty one for every reader.</summary>
    private static bool EraseXmp(byte[] file)
    {
        var erased = false;
        for (var at = Next(file, "<x:xmpmeta"u8, 0); at >= 0; at = Next(file, "<x:xmpmeta"u8, at + 1))
        {
            var end = Next(file, "</x:xmpmeta>"u8, at);
            if (end < 0)
            {
                break;
            }

            file.AsSpan(at, end + "</x:xmpmeta>".Length - at).Fill((byte)' ');
            erased = true;
        }

        return erased;
    }

    /// <summary>A JPEG's text segments: XMP in any form (APP1 without EXIF), IPTC (APP13) and comments.</summary>
    private static bool EraseJpegText(byte[] file)
    {
        if (CapturePhotoFormat.Sniff(file) != CapturePhotoKind.Jpeg)
        {
            return false;
        }

        List<JpegPiece> pieces;
        try
        {
            pieces = JpegStructure.Parse(file);
        }
        catch (InvalidDataException)
        {
            return false; // Broken: the pipeline refuses the photo by itself.
        }

        var erased = false;
        foreach (var piece in pieces.Where(p => p.Marker is 0xE1 or 0xED or 0xFE && p.Length > 4))
        {
            var payload = file.AsSpan(piece.Start + 4, piece.Length - 4);
            if (!payload.StartsWith("Exif\0\0"u8) && payload.ContainsAnyExcept((byte)0))
            {
                payload.Clear();
                erased = true;
            }
        }

        return erased;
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
