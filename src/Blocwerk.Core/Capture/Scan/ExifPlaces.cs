// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Finds what can name a place or a person in one EXIF (TIFF) block: everything but the fields of <see cref="ExifKeptTags"/>.
/// So the GPS block goes, all other text, the maker's private block, the preview picture, and bytes no field points to. It
/// only says what to overwrite, and only inside the block's own bytes: a value that runs out of them, or over anything that
/// stays, is an <see cref="InvalidDataException"/>, because then its length or its place is wrong.
/// </summary>
internal static class ExifPlaces
{
    private const ushort TagGpsIfd = 0x8825;
    private const ushort TagExifIfd = 0x8769;
    private const ushort TagMakerNote = 0x927C;
    private const ushort TagInteropIfd = 0xA005;
    private const ushort TagPreview = 0x0201;
    private const ushort TagPreviewBytes = 0x0202;
    private const int HeaderBytes = 8;
    private const int EntryBytes = 12;

    /// <summary>The most entries a block may list; more means the bytes are not one.</summary>
    private const int MaxEntries = 512;

    /// <summary>The most blocks followed; a photo has three or four.</summary>
    private const int MaxBlocks = 16;

    /// <summary>Adds what is to be overwritten in the TIFF at <paramref name="at"/> to <paramref name="writes"/>.</summary>
    /// <param name="file">The photo.</param>
    /// <param name="at">The TIFF.</param>
    /// <param name="writes">What is to be overwritten.</param>
    /// <param name="knownEnd">
    /// Whether the TIFF must end with what its fields point to. In a HEIC a wrong length can reach into the picture, and the
    /// picture's own place in the index can be wrong too; bytes that nothing explains may then be the picture's.
    /// </param>
    public static void Collect(byte[] file, ByteRange at, List<PhotoWrite> writes, bool knownEnd)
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
        List<ByteRange> inEntries = [];
        foreach (var entry in blocks.SelectMany(Entries))
        {
            var tag = U16(tiff, entry, little);
            var value = Value(tiff, entry, little);
            if (ExifKeptTags.Contains(tag))
            {
                stays.Add(value ?? default);
                continue;
            }

            if (value is not { Length: > 0 } behind)
            {
                inEntries.Add(new(entry + 8, entry + 12));
            }
            else
            {
                goes.Add(behind);
            }

            if (value is null && tag != TagMakerNote)
            {
                throw Broken(); // The maker's block is cleared with the rest, whatever length it claims.
            }
        }

        var places = GpsBlocks(tiff, blocks, little, goes);
        goes.RemoveAll(v => v.Length == 0);
        if (goes.Any(v => stays.Concat(places).Any(v.Overlaps)) || places.Any(p => stays.Any(p.Overlaps)))
        {
            throw Broken();
        }

        if (knownEnd && tiff[End(tiff, blocks, places, [.. stays, .. goes], little)..].ContainsAnyExcept((byte)0))
        {
            throw Broken();
        }

        writes.AddRange(Between(stays, at.Length).Concat(inEntries).Select(r => new PhotoWrite(new(at.Start + r.Start, at.Start + r.End), 0)));
    }

    /// <summary>Where the last thing ends that a field points to: the known ranges, the compatibility block, the preview picture and its block.</summary>
    private static int End(ReadOnlySpan<byte> tiff, List<ByteRange> blocks, List<ByteRange> places, List<ByteRange> values, bool little)
    {
        List<ByteRange> all = [.. blocks, .. places];
        var more = Pointers(tiff, blocks, TagInteropIfd, little);
        more.Add(U32(tiff, blocks[0].End, little));
        foreach (var pointer in more)
        {
            if (Block(tiff, pointer, little) is not { } block)
            {
                continue;
            }

            all.Add(block);
            values.AddRange(Values(tiff, block, little));
            if (Pointers(tiff, [block], TagPreview, little) is [var start] && Pointers(tiff, [block], TagPreviewBytes, little) is [var bytes]
                && start + bytes <= tiff.Length)
            {
                values.Add(new((int)start, (int)(start + bytes)));
            }
        }

        // Behind a block's entries stand 4 more bytes: where the next block is.
        return Math.Min(tiff.Length, Math.Max(values.Max(v => v.End), all.Max(b => b.End) + 4));
    }

    private static List<ByteRange> Values(ReadOnlySpan<byte> tiff, ByteRange block, bool little)
    {
        List<ByteRange> values = [];
        foreach (var entry in Entries(block))
        {
            values.Add(Value(tiff, entry, little) ?? default);
        }

        return values;
    }

    /// <summary>The GPS blocks; their values are added to <paramref name="goes"/>.</summary>
    private static List<ByteRange> GpsBlocks(ReadOnlySpan<byte> tiff, List<ByteRange> blocks, bool little, List<ByteRange> goes)
    {
        List<ByteRange> places = [];
        var pointers = Pointers(tiff, blocks, TagGpsIfd, little);
        if (pointers.Count > MaxBlocks)
        {
            throw Broken();
        }

        foreach (var pointer in pointers)
        {
            var block = Block(tiff, pointer, little) ?? throw Broken();
            places.Add(block);
            foreach (var entry in Entries(block))
            {
                goes.Add(Value(tiff, entry, little) ?? throw Broken());
            }
        }

        return places;
    }

    /// <summary>All of the block's bytes that lie in none of the ranges that stay.</summary>
    private static List<ByteRange> Between(List<ByteRange> stays, int length)
    {
        List<ByteRange> between = [];
        var from = 0;
        foreach (var range in stays.Where(r => r.Length > 0).OrderBy(r => r.Start))
        {
            if (range.Start > from)
            {
                between.Add(new(from, range.Start));
            }

            from = Math.Max(from, range.End);
        }

        between.Add(new(from, length));
        return between;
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
    /// The first block and the camera's own (EXIF), wherever one is pointed at. The preview picture's block is left out: it goes
    /// with everything else that does not stay.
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
