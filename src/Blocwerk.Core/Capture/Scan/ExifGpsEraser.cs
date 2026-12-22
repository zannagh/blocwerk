// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Erases the GPS block of every EXIF (TIFF) block in a file, and whatever can hold a person's name there: the fields for
/// names, all free text, and the camera maker's private block. In place; the other EXIF tags stay.
/// </summary>
internal static class ExifGpsEraser
{
    private const ushort TagGpsIfd = 0x8825;
    private const ushort TagExifIfd = 0x8769;
    private const int EntryBytes = 12;

    /// <summary>The most entries a block may list; more means the bytes are not one.</summary>
    private const int MaxEntries = 512;

    /// <summary>The fields that can hold a person's name. None of them is read here or by the scan pipeline.</summary>
    private static readonly ushort[] PersonalTags =
    [
        0x013B, 0x8298, 0xA430, 0xA437, 0xA438, // Artist, Copyright, CameraOwnerName, Photographer, ImageEditor
        0x010D, 0x010E, 0x9286, 0xA436, // DocumentName, ImageDescription, UserComment, ImageTitle
        0x9C9B, 0x9C9C, 0x9C9D, 0x9C9E, 0x9C9F, // Windows: XPTitle, XPComment, XPAuthor, XPKeywords, XPSubject
        0x013C, // HostComputer
        0x02BC, 0x83BB, 0x8649, // XMP, IPTC and Photoshop's block, kept in EXIF
        0x927C, // MakerNote
    ];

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

    /// <summary>Whether <paramref name="tiff"/>, the photo's own EXIF block, can be read and has no GPS entries and nothing personal.</summary>
    public static bool IsClean(ReadOnlySpan<byte> tiff)
    {
        var little = tiff.StartsWith("II*\0"u8);
        if (!little && !tiff.StartsWith("MM\0*"u8))
        {
            return false;
        }

        return Entries(tiff, U32(tiff, 4, little), little) is { } ifd0
               && (Pointer(tiff, ifd0, TagGpsIfd, little) is not { } gps || Entries(tiff, gps, little) is { Count: 0 })
               && !HasPersonal(tiff, ifd0, little);
    }

    private static PhotoPlaceResult Erase(byte[] file, ReadOnlySpan<byte> header, bool little)
    {
        var result = PhotoPlaceResult.Clean;
        for (var at = Next(file, header, 0); at >= 0; at = Next(file, header, at + 1))
        {
            var marked = file.AsSpan(0, at).EndsWith("Exif\0\0"u8);
            var one = EraseTiff(file.AsSpan(at, (marked ? SegmentEnd(file, at) : file.Length) - at), little, marked);
            result = one > result ? one : result;
        }

        return result;
    }

    /// <summary>
    /// Where the block at <paramref name="at"/>, behind EXIF's mark, must end: in a JPEG with its segment, so that a wrong
    /// length in it never reaches the picture.
    /// </summary>
    private static int SegmentEnd(byte[] file, int at)
    {
        const int head = 10; // The marker, the segment's length, and EXIF's mark.
        return at >= head && file[at - head] == 0xFF && file[at - head + 1] == 0xE1
            ? Math.Clamp(at - head + 2 + BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(at - head + 2)), at, file.Length)
            : file.Length;
    }

    private static PhotoPlaceResult EraseTiff(Span<byte> tiff, bool little, bool marked)
    {
        if (Entries(tiff, U32(tiff, 4, little), little) is not { } ifd0)
        {
            return marked ? PhotoPlaceResult.Unreadable : PhotoPlaceResult.Clean;
        }

        // The place first: a broken entry that points into the block must not hide it.
        var place = Pointer(tiff, ifd0, TagGpsIfd, little) is not { } pointer ? PhotoPlaceResult.Clean
            : Entries(tiff, pointer, little) is { } gps ? EraseBlock(tiff, gps, little)
            : PhotoPlaceResult.Unreadable;
        var personal = ErasePersonal(tiff, ifd0, little);
        return place > personal ? place : personal;
    }

    /// <summary>Clears the values of <see cref="PersonalTags"/>; the entries stay, empty.</summary>
    private static PhotoPlaceResult ErasePersonal(Span<byte> tiff, (int First, int Count) ifd0, bool little)
    {
        if (PersonalValues(tiff, ifd0, little) is not { } values)
        {
            return PhotoPlaceResult.Unreadable;
        }

        var result = PhotoPlaceResult.Clean;
        foreach (var (start, length) in values)
        {
            if (start + length > tiff.Length)
            {
                return PhotoPlaceResult.Unreadable;
            }

            var value = tiff.Slice((int)start, (int)length);
            if (value.ContainsAnyExcept((byte)0))
            {
                value.Clear();
                result = PhotoPlaceResult.Erased;
            }
        }

        return result;
    }

    private static bool HasPersonal(ReadOnlySpan<byte> tiff, (int First, int Count) ifd0, bool little)
    {
        if (PersonalValues(tiff, ifd0, little) is not { } values)
        {
            return true;
        }

        foreach (var (start, length) in values)
        {
            if (start + length <= tiff.Length && tiff.Slice((int)start, (int)length).ContainsAnyExcept((byte)0))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Where <see cref="PersonalTags"/> stand: in the first block, in the camera's own (EXIF) and in the thumbnail's. Null when the camera's
    /// block cannot be read. A thumbnail's block that is none is left alone: some cameras write anything there.
    /// </summary>
    private static List<(long Start, long Length)>? PersonalValues(ReadOnlySpan<byte> tiff, (int First, int Count) ifd0, bool little)
    {
        List<(int First, int Count)> blocks = [ifd0];
        if (Pointer(tiff, ifd0, TagExifIfd, little) is { } pointer)
        {
            if (Entries(tiff, pointer, little) is not { } exif)
            {
                return null;
            }

            blocks.Add(exif);
        }

        if (Entries(tiff, U32(tiff, ifd0.First + (ifd0.Count * EntryBytes), little), little) is { } thumbnail)
        {
            blocks.Add(thumbnail);
        }

        List<(long Start, long Length)> values = [];
        foreach (var block in blocks)
        {
            for (var i = 0; i < block.Count; i++)
            {
                var entry = block.First + (i * EntryBytes);
                if (PersonalTags.Contains(U16(tiff, entry, little)))
                {
                    var bytes = U32(tiff, entry + 4, little) * TypeBytes(U16(tiff, entry + 2, little));
                    values.Add(bytes > 4 ? (U32(tiff, entry + 8, little), bytes) : (entry + 8, 4));
                }
            }
        }

        return values;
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

    private static long? Pointer(ReadOnlySpan<byte> tiff, (int First, int Count) ifd0, ushort tag, bool little)
    {
        for (var i = 0; i < ifd0.Count; i++)
        {
            var entry = ifd0.First + (i * EntryBytes);
            if (U16(tiff, entry, little) == tag)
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
