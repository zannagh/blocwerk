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
    /// <summary>The most EXIF, XMP and other data items a HEIC may have, and pieces of the latter; an iPhone's has four. More would only keep the server busy.</summary>
    private const int MaxMetadataItems = 16;

    /// <summary>
    /// A JPEG's segments that only describe the picture (XMP, IPTC, comments, what else a program put there, and any EXIF after
    /// the first), and everything behind its end. Kept are the picture's own, and of the colour profile and the first EXIF
    /// what <see cref="IccTexts"/> and <see cref="ExifPlaces"/> leave.
    /// </summary>
    public static List<PhotoWrite> InJpeg(byte[] file)
    {
        List<PhotoWrite> writes = [];
        var pieces = JpegStructure.Parse(file);
        List<ByteRange> profile = [];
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
            else if (piece.Marker == 0xE2 && bytes.StartsWith("ICC_PROFILE\0"u8))
            {
                profile.Add(payload);
            }
            else if (!IsNeeded(piece.Marker))
            {
                writes.Add(new(payload, 0));
            }
        }

        if (profile.Count > 0)
        {
            IccTexts.Collect(file, ProfilePieces(file, profile), writes);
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
    /// A HEIC's XMP items whole, what goes of its EXIF items, and what <see cref="HeicTexts"/> finds. An item that lies over a picture, another item or the file's
    /// structure has a wrong place or length, and nothing of the file may be written then.
    /// </summary>
    public static List<PhotoWrite> InHeic(byte[] file)
    {
        var (items, structure) = HeifIndex.Read(file);
        List<PhotoWrite> writes = [];
        if (items.Count(i => i.IsExif || i.IsXmp || i.IsOtherData) > MaxMetadataItems
            || items.Where(i => i.IsOtherData).Sum(i => i.Extents?.Count ?? 0) > MaxMetadataItems)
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

        HeicTexts.Collect(file, items, structure, writes);
        return writes;
    }

    /// <summary>A JPEG's colour profile, which may be split: behind the mark, each piece says which one of how many it is.</summary>
    private static List<ByteRange> ProfilePieces(byte[] file, List<ByteRange> segments)
    {
        const int numberAt = 12;
        var sorted = segments.Where(s => s.Length > numberAt + 2).OrderBy(s => file[s.Start + numberAt]).ToList();
        if (sorted.Count != segments.Count || sorted.Index().Any(s => file[s.Item.Start + numberAt] != s.Index + 1 || file[s.Item.Start + numberAt + 1] != sorted.Count))
        {
            throw new InvalidDataException("The JPEG's colour profile is not whole.");
        }

        return sorted.ConvertAll(s => s with { Start = s.Start + numberAt + 2 });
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

    private static bool IsNeeded(byte marker) => marker is 0xE0 or 0xEE; // JFIF, and Adobe's colour transform
}
