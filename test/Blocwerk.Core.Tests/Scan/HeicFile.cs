// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>
/// Builds a HEIC file with a real index, laid out like an iPhone's: ftyp, meta (iinf, iloc), then mdat with the metadata
/// first and the picture's bytes right behind it, where a wrong length would reach them.
/// </summary>
internal static class HeicFile
{
    public const string Xmp = "application/rdf+xml";

    /// <summary>A data item with a name, as an iPhone writes one for its photo styles.</summary>
    public const string NamedData = "named uri";

    /// <summary>A text item with a name.</summary>
    public const string NamedText = "named text";

    /// <summary>The picture's bytes, always the last ones of the file.</summary>
    public static readonly byte[] Picture = [.. Enumerable.Range(0, 200).Select(i => (byte)(0xA0 + (i % 64)))];

    /// <summary>The file.</summary>
    /// <param name="items">The metadata, in order: the type (<see cref="Xmp"/> makes a mime item), the bytes, and how much longer than them the index calls it.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Build(params (string Type, byte[] Bytes, int TooLong)[] items) => Build(Picture, items);

    /// <summary>The file with another picture.</summary>
    /// <param name="picture">The picture's bytes.</param>
    /// <param name="items">The metadata.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Build(byte[] picture, params (string Type, byte[] Bytes, int TooLong)[] items) => Build(picture, [], [], items);

    /// <summary>The file with more boxes.</summary>
    /// <param name="picture">The picture's bytes.</param>
    /// <param name="inIndex">Boxes behind the index's own.</param>
    /// <param name="before">Boxes before the picture's data.</param>
    /// <param name="items">The metadata.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Build(byte[] picture, byte[] inIndex, byte[] before, params (string Type, byte[] Bytes, int TooLong)[] items)
    {
        byte[] ftyp = Box("ftyp", [.. "heic"u8, 0, 0, 0, 0, .. "mif1heic"u8]);
        (string Type, byte[] Bytes, int TooLong)[] all = [.. items, ("hvc1", picture, 0)];
        var start = ftyp.Length + Meta(all, 0, inIndex).Length + before.Length + 8;
        return [.. ftyp, .. Meta(all, start, inIndex), .. before, .. Box("mdat", [.. all.SelectMany(i => i.Bytes)])];
    }

    /// <summary>An EXIF item as phones write it: the offset of the TIFF, EXIF's mark, the TIFF.</summary>
    /// <param name="tiff">The TIFF.</param>
    /// <param name="tooLong">How much longer than its bytes the index calls it.</param>
    /// <returns>The item.</returns>
    public static (string Type, byte[] Bytes, int TooLong) Exif(byte[] tiff, int tooLong = 0) =>
        ("Exif", [0, 0, 0, 6, .. "Exif\0\0"u8, .. tiff], tooLong);

    /// <summary>A box.</summary>
    /// <param name="type">Its type.</param>
    /// <param name="body">Its content.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Box(string type, byte[] body) => [.. U32(body.Length + 8), .. Encoding.ASCII.GetBytes(type), .. body];

    private static byte[] Meta((string Type, byte[] Bytes, int TooLong)[] items, int start, byte[] more)
    {
        List<byte> types = [0, 0, 0, 0, .. U16(items.Length)];
        List<byte> places = [1, 0, 0, 0, 0x44, 0, .. U16(items.Length)];
        for (var i = 0; i < items.Length; i++)
        {
            var (type, bytes, tooLong) = items[i];
            byte[] kind = type switch
            {
                Xmp => [.. "mime"u8, 0, .. Encoding.ASCII.GetBytes(type), 0],
                NamedData => [.. "uri "u8, .. "Alices data\0tag:example.com,2026:data\0"u8],
                NamedText => [.. "mime"u8, .. "Alices text\0text/plain\0"u8],
                _ => [.. Encoding.ASCII.GetBytes(type), 0],
            };
            types.AddRange(Box("infe", [2, 0, 0, 0, .. U16(i + 1), 0, 0, .. kind]));
            places.AddRange([.. U16(i + 1), 0, 0, 0, 0, .. U16(1), .. U32(start), .. U32(bytes.Length + tooLong)]);
            start += bytes.Length;
        }

        return Box("meta", [0, 0, 0, 0, .. Box("iinf", [.. types]), .. Box("iloc", [.. places]), .. more]);
    }

    private static byte[] U16(int value) => [(byte)(value >> 8), (byte)value];

    private static byte[] U32(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }
}
