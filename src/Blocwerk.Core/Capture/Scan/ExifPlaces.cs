// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Finds what names a place in one EXIF (TIFF) block: every GPS block with its values, and an XMP packet kept as a field. It
/// only says what to overwrite, and only inside the block's own bytes: a value that runs out of them, or over anything that
/// stays, is an <see cref="InvalidDataException"/>, because then its length or its place is wrong.
/// </summary>
internal static class ExifPlaces
{
    private const ushort TagGpsIfd = 0x8825;
    private const ushort TagExifIfd = 0x8769;
    private const ushort TagXmp = 0x02BC;
    private const ushort TagMakerNote = 0x927C;
    private const int HeaderBytes = 8;
    private const int EntryBytes = 12;

    /// <summary>The most entries a block may list; more means the bytes are not one.</summary>
    private const int MaxEntries = 512;

    /// <summary>The most blocks followed; a photo has three or four.</summary>
    private const int MaxBlocks = 16;

    /// <summary>Adds what is to be overwritten in the TIFF at <paramref name="at"/> to <paramref name="writes"/>.</summary>
    public static void Collect(byte[] file, ByteRange at, List<PhotoWrite> writes)
    {
        ReadOnlySpan<byte> tiff = file.AsSpan(at.Start, at.Length);
        var little = tiff.StartsWith("II*\0"u8);
        if (!little && !tiff.StartsWith("MM\0*"u8))
        {
            throw Broken();
        }

        var blocks = Blocks(tiff, little);
        List<ByteRange> stays = [new(0, HeaderBytes), .. blocks];
        List<ByteRange> goes = [];
        foreach (var entry in blocks.SelectMany(Entries))
        {
            var tag = U16(tiff, entry, little);
            var value = Value(tiff, entry, little);
            if (tag == TagXmp)
            {
                goes.Add(value ?? throw Broken());
            }
            else if (tag != TagMakerNote && value is { } kept)
            {
                stays.Add(kept); // The maker's block is nothing to rely on: programs break its length.
            }
        }

        List<ByteRange> places = [];
        foreach (var pointer in Pointers(tiff, blocks, TagGpsIfd, little))
        {
            var block = Block(tiff, pointer, little) ?? throw Broken();
            places.Add(block);
            foreach (var entry in Entries(block))
            {
                goes.Add(Value(tiff, entry, little) ?? throw Broken());
            }
        }

        goes.RemoveAll(v => v.Length == 0);
        if (goes.Any(v => stays.Concat(places).Any(v.Overlaps)) || places.Any(p => stays.Any(p.Overlaps)))
        {
            throw Broken();
        }

        writes.AddRange(goes.Concat(places).Select(r => new PhotoWrite(new(at.Start + r.Start, at.Start + r.End), 0)));
    }

    /// <summary>
    /// Whether the bytes at <paramref name="tiff"/>, which start with a TIFF header, still name a place: a GPS block with entries.
    /// Behind EXIF's own mark (<paramref name="marked"/>) a block that cannot be read counts too.
    /// </summary>
    public static bool NamesAPlace(ReadOnlySpan<byte> tiff, bool marked)
    {
        var little = tiff[0] == (byte)'I';
        if (Block(tiff, U32(tiff, 4, little), little) is not { } first)
        {
            return marked;
        }

        foreach (var pointer in Pointers(tiff, [first], TagGpsIfd, little))
        {
            if (Block(tiff, pointer, little) is not { Length: 2 })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The first block, the camera's own (EXIF) wherever one is pointed at, and the thumbnail's. A thumbnail's that is none is
    /// left out: some cameras write anything there.
    /// </summary>
    private static List<ByteRange> Blocks(ReadOnlySpan<byte> tiff, bool little)
    {
        List<ByteRange> blocks = [Block(tiff, U32(tiff, 4, little), little) ?? throw Broken()];
        for (var i = 0; i < blocks.Count; i++)
        {
            List<ByteRange> found = [];
            foreach (var pointer in Pointers(tiff, [blocks[i]], TagExifIfd, little))
            {
                found.Add(Block(tiff, pointer, little) ?? throw Broken());
            }

            if (Block(tiff, U32(tiff, blocks[i].End, little), little) is { } next)
            {
                found.Add(next);
            }

            blocks.AddRange(found.Distinct().Except(blocks).ToList());
            if (blocks.Count > MaxBlocks)
            {
                throw Broken();
            }
        }

        return blocks;
    }

    private static List<long> Pointers(ReadOnlySpan<byte> tiff, List<ByteRange> blocks, ushort tag, bool little)
    {
        List<long> pointers = [];
        foreach (var entry in blocks.SelectMany(Entries))
        {
            if (U16(tiff, entry, little) == tag)
            {
                pointers.Add(U32(tiff, entry + 8, little));
            }
        }

        return pointers.Distinct().ToList();
    }

    /// <summary>
    /// Where an entry's value stands outside its block; an empty range when the entry itself holds it (up to 4 bytes). Null when
    /// it does not fit, or its type is unknown.
    /// </summary>
    private static ByteRange? Value(ReadOnlySpan<byte> tiff, int entry, bool little)
    {
        var each = TypeBytes(U16(tiff, entry + 2, little));
        var bytes = U32(tiff, entry + 4, little) * each;
        if (each == 0)
        {
            return null;
        }

        if (bytes <= 4)
        {
            return default(ByteRange);
        }

        var start = U32(tiff, entry + 8, little);
        return start + bytes <= tiff.Length ? new ByteRange((int)start, (int)(start + bytes)) : null;
    }

    /// <summary>The block at <paramref name="offset"/>, its count and its entries; null when none fits there.</summary>
    private static ByteRange? Block(ReadOnlySpan<byte> tiff, long offset, bool little)
    {
        if (offset < HeaderBytes || offset + 2 > tiff.Length)
        {
            return null;
        }

        var count = U16(tiff, (int)offset, little);
        var end = offset + 2 + (count * EntryBytes);
        return count <= MaxEntries && end <= tiff.Length ? new ByteRange((int)offset, (int)end) : null;
    }

    private static IEnumerable<int> Entries(ByteRange block) =>
        Enumerable.Range(0, (block.Length - 2) / EntryBytes).Select(i => block.Start + 2 + (i * EntryBytes));

    /// <summary>The bytes of one value; 0 for a type that does not exist.</summary>
    private static long TypeBytes(ushort type) => type switch
    {
        1 or 2 or 6 or 7 or 129 => 1,
        3 or 8 => 2,
        4 or 9 or 11 or 13 => 4,
        5 or 10 or 12 or 16 or 17 or 18 => 8,
        _ => 0,
    };

    private static ushort U16(ReadOnlySpan<byte> tiff, int at, bool little) => little
        ? BinaryPrimitives.ReadUInt16LittleEndian(tiff[at..])
        : BinaryPrimitives.ReadUInt16BigEndian(tiff[at..]);

    private static long U32(ReadOnlySpan<byte> tiff, int at, bool little) => at + 4 > tiff.Length ? 0
        : little ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[at..]) : BinaryPrimitives.ReadUInt32BigEndian(tiff[at..]);

    private static InvalidDataException Broken() => new("The photo's EXIF block cannot be read to the end.");
}
