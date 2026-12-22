// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text;

namespace Blocwerk.Core.Capture;

/// <summary>
/// The whole index of a HEIC file (ISO/IEC 23008-12): every item with its type and where its bytes are. Stricter than
/// <see cref="HeifExifLocator"/>, because it is read to write into the file: an index that is not whole is an
/// <see cref="InvalidDataException"/> (or one of the exceptions of <see cref="HeifBoxCursor"/>).
/// </summary>
internal static class HeifIndex
{
    /// <summary>An iPhone photo has about 100 items; the limit keeps a hostile file from spinning.</summary>
    private const int MaxItems = 8192;

    /// <summary>Reads the index.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The items, and the bytes of the file's own structure, which no item may lie in.</returns>
    public static (List<HeifItem> Items, List<ByteRange> Structure) Read(byte[] file)
    {
        var ftyp = HeifExifLocator.FindBox(file, 0, file.Length, "ftyp") ?? throw Broken("ftyp");
        var meta = HeifExifLocator.FindBox(file, 0, file.Length, "meta") ?? throw Broken("meta");
        var children = meta.Payload + 4; // meta is a FullBox
        var iinf = HeifExifLocator.FindBox(file, children, meta.End, "iinf") ?? throw Broken("iinf");
        var iloc = HeifExifLocator.FindBox(file, children, meta.End, "iloc") ?? throw Broken("iloc");
        var idat = HeifExifLocator.FindBox(file, children, meta.End, "idat");

        var places = Places(file, iloc, idat);
        var types = Types(file, iinf);
        if (places.Keys.Except(types.Select(t => t.Id)).Any())
        {
            throw Broken("iinf"); // Bytes in use, and the list does not say by what.
        }

        var items = types.Select(t => new HeifItem(t.Type, t.ContentType, places.GetValueOrDefault(t.Id), t.Name)).ToList();
        List<ByteRange> structure = [new(0, ftyp.End), new(meta.Payload - 8, idat?.Payload ?? meta.End)];
        if (idat is { } data)
        {
            structure.Add(new(data.End, meta.End));
        }

        return (items, structure);
    }

    private static List<(uint Id, string Type, string ContentType, ByteRange Name)> Types(byte[] file, HeifBox iinf)
    {
        var r = new HeifBoxCursor(file, iinf.Payload);
        var version = r.Read(1);
        r.Skip(3);
        var count = r.Read(version == 0 ? 2 : 4);
        var pos = iinf.Payload + 4 + (version == 0 ? 2 : 4);
        List<(uint Id, string Type, string ContentType, ByteRange Name)> types = [];
        for (var i = 0L; i < count; i++)
        {
            if (types.Count == MaxItems || HeifExifLocator.FindBox(file, pos, iinf.End, "infe") is not { } infe)
            {
                throw Broken("iinf");
            }

            types.Add(TypeOf(file, infe));
            pos = infe.End;
        }

        return types;
    }

    private static (uint Id, string Type, string ContentType, ByteRange Name) TypeOf(byte[] file, HeifBox infe)
    {
        var version = file[infe.Payload];
        var idAt = infe.Payload + 4;
        var typeAt = idAt + (version == 3 ? 4 : 2) + 2;
        if (version is not (2 or 3) || typeAt + 4 > infe.End)
        {
            throw Broken("infe"); // Older entries name no type.
        }

        var id = version == 3 ? BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(idAt)) : BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(idAt));
        var type = Encoding.Latin1.GetString(file, typeAt, 4);

        // Behind the type: the item's name, then a mime item's content type, each with a zero at its end.
        var texts = Encoding.Latin1.GetString(file, typeAt + 4, infe.End - typeAt - 4).Split('\0');
        return (id, type, type == "mime" && texts.Length > 1 ? texts[1] : string.Empty, new(typeAt + 4, typeAt + 4 + texts[0].Length));
    }

    private static Dictionary<uint, IReadOnlyList<ByteRange>> Places(byte[] file, HeifBox iloc, HeifBox? idat)
    {
        var r = new HeifBoxCursor(file, iloc.Payload);
        var version = r.Read(1);
        r.Skip(3);
        var sizes = (int)r.Read(2);
        var count = r.Read(version < 2 ? 2 : 4);
        if (version > 2 || count > MaxItems)
        {
            throw Broken("iloc");
        }

        Dictionary<uint, IReadOnlyList<ByteRange>> places = [];
        var total = 0L;
        for (var i = 0L; i < count; i++)
        {
            var id = (uint)r.Read(version < 2 ? 2 : 4);
            var method = version == 0 ? 0 : r.Read(2) & 0xF;
            if (r.Read(2) != 0 || method > 1)
            {
                throw Broken("iloc"); // Not simply bytes of this file: then nobody can say where the picture is.
            }

            var baseOffset = r.Read((sizes >> 4) & 0xF);
            var extents = r.Read(2);
            total += extents;
            if (total > MaxItems)
            {
                throw Broken("iloc");
            }

            var ranges = new List<ByteRange>();
            for (var k = 0L; k < extents; k++)
            {
                r.Skip(version == 0 ? 0 : sizes & 0xF);
                var offset = checked(baseOffset + r.Read(sizes >> 12));
                var length = r.Read((sizes >> 8) & 0xF);
                ranges.Add(Range(file, method, idat, offset, length) ?? throw Broken("iloc"));
            }

            if (!places.TryAdd(id, ranges))
            {
                throw Broken("iloc");
            }
        }

        return places;
    }

    /// <summary>An extent as a range of the file; a length of 0 means up to the end.</summary>
    private static ByteRange? Range(byte[] file, long method, HeifBox? idat, long offset, long length)
    {
        ByteRange? within = method switch
        {
            0 => new(0, file.Length),
            1 when idat is { } data => new(data.Payload, data.End),
            _ => null,
        };
        if (within is not { } limit || offset >= limit.Length || length > limit.Length - offset)
        {
            return null;
        }

        var start = limit.Start + (int)offset;
        return new(start, length == 0 ? limit.End : start + (int)length);
    }

    private static InvalidDataException Broken(string box) => new($"The HEIC file's index cannot be read ({box}).");
}
