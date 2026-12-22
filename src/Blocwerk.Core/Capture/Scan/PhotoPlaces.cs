// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Finds everything in a photo that can name a person or the place it was taken at, by the file's own structure: a JPEG's segments, the
/// items a HEIC's index names. What the structure does not explain is an <see cref="InvalidDataException"/>.
/// </summary>
internal static class PhotoPlaces
{
    /// <summary>The most EXIF and XMP items a HEIC may have; an iPhone's has three. More would only keep the server busy.</summary>
    private const int MaxMetadataItems = 16;

    /// <summary>
    /// A JPEG's segments that only describe the picture (XMP, IPTC, comments, what else a program put there, and any EXIF after
    /// the first), and everything behind its end. Kept are the picture's own, the colour profile, and the first EXIF, in which
    /// <see cref="ExifPlaces"/> finds what goes.
    /// </summary>
    public static List<PhotoWrite> InJpeg(byte[] file)
    {
        List<PhotoWrite> writes = [];
        var pieces = JpegStructure.Parse(file);
        var exifSeen = false;
        foreach (var piece in pieces.Where(p => p.Marker is (>= 0xE0 and <= 0xEF) or 0xFE && p.Length > 4))
        {
            var payload = new ByteRange(piece.Start + 4, piece.Start + piece.Length);
            var bytes = file.AsSpan(payload.Start, payload.Length);
            if (piece.Marker == 0xE1 && !exifSeen && bytes.StartsWith("Exif\0\0"u8))
            {
                exifSeen = true;
                ExifPlaces.Collect(file, payload with { Start = payload.Start + 6 }, writes, knownEnd: false);
            }
            else if (!IsNeeded(piece.Marker, bytes))
            {
                writes.Add(new(payload, 0));
            }
        }

        var end = pieces.Count > 0 ? pieces[^1].Start + pieces[^1].Length : 2;
        while (file[end] == 0xFF)
        {
            end++;
        }

        writes.Add(new(new(end + 1, file.Length), 0)); // `end` is the end marker's second byte.
        return writes;
    }

    /// <summary>
    /// A HEIC's XMP items whole, and what goes of its EXIF items. An item that lies over a picture, another item or the file's
    /// structure has a wrong place or length, and nothing of the file may be written then.
    /// </summary>
    public static List<PhotoWrite> InHeic(byte[] file)
    {
        var (items, structure) = HeifIndex.Read(file);
        List<PhotoWrite> writes = [];
        if (items.Count(i => i.IsExif || i.IsXmp) > MaxMetadataItems)
        {
            throw new InvalidDataException("The HEIC file has too many metadata items.");
        }

        foreach (var item in items.Where(i => i.IsExif || i.IsXmp))
        {
            var others = items.Where(i => item.IsXmp ? !i.IsXmp : !i.IsExif).SelectMany(i => i.Extents ?? []).Concat(structure);
            if (item.Extents is not { Count: > 0 } extents || others.Any(o => extents.Any(o.Overlaps)))
            {
                throw new InvalidDataException("The HEIC file's metadata does not lie where its index says.");
            }

            if (item.IsXmp && !IsWholeXmp(file, extents))
            {
                throw new InvalidDataException("The HEIC file's XMP does not start or end where its index says.");
            }

            if (item.IsXmp)
            {
                writes.AddRange(extents.Select(e => new PhotoWrite(e, (byte)' '))); // Spaces are an empty packet for every reader.
            }
            else
            {
                ExifPlaces.Collect(file, Tiff(file, extents), writes, knownEnd: true);
            }
        }

        return writes;
    }

    /// <summary>
    /// Whether an XMP item holds text from its first tag to its last, and nothing else but padding (or was blanked before).
    /// When the index places the picture wrongly too, the overlap with it does not show; this does.
    /// </summary>
    private static bool IsWholeXmp(byte[] file, IReadOnlyList<ByteRange> extents)
    {
        var text = extents.SelectMany(e => file[e.Start..e.End]).ToArray().AsSpan().Trim(" \t\r\n\0"u8);
        if (text.StartsWith(Encoding.UTF8.Preamble))
        {
            text = text[Encoding.UTF8.Preamble.Length..];
        }

        return text.IsEmpty || (text[0] == (byte)'<' && text[^1] == (byte)'>');
    }

    /// <summary>An EXIF item's first 4 bytes say how far behind them the TIFF header is.</summary>
    private static ByteRange Tiff(byte[] file, IReadOnlyList<ByteRange> extents)
    {
        if (extents.Count != 1 || extents[0].Length <= 4)
        {
            throw new InvalidDataException("The HEIC file's EXIF is empty or in pieces.");
        }

        var item = extents[0];
        var start = item.Start + 4L + BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(item.Start));
        return start < item.End
            ? item with { Start = (int)start }
            : throw new InvalidDataException("The HEIC file's EXIF does not start where it says.");
    }

    private static bool IsNeeded(byte marker, ReadOnlySpan<byte> payload) => marker switch
    {
        0xE0 or 0xEE => true, // JFIF, and Adobe's colour transform
        0xE2 => payload.StartsWith("ICC_PROFILE\0"u8),
        _ => false,
    };
}
