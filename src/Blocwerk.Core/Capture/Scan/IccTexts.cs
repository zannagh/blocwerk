// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Finds the texts of a photo's colour profile (ICC.1): a profile made for one screen is often called after its owner, and can
/// hold the screen's serial number. The numbers the colours are computed with stay, those of an unknown kind too (an iPhone
/// adds some for HDR), so the picture looks the same.
/// </summary>
internal static class IccTexts
{
    private const int HeaderBytes = 128;
    private const int IdAt = 84;
    private const int IdBytes = 16;

    /// <summary>More than any profile has; it keeps a hostile one from spinning.</summary>
    private const int MaxTags = 100;

    /// <summary>The tag types that hold text, or describe a device or the profile's history.</summary>
    private static readonly HashSet<string> TextTypes =
        ["desc", "mluc", "text", "utf8", "ut16", "ZXML", "zxml", "dict", "data", "pseq", "psid", "mmod"];

    /// <summary>Collects what goes: the texts, and the profile's checksum, which no longer fits then (zero means "none").</summary>
    /// <param name="file">The photo.</param>
    /// <param name="pieces">Where the profile's bytes are, in order (a JPEG may split it).</param>
    /// <param name="writes">Where the finds go.</param>
    /// <exception cref="InvalidDataException">It is not a whole colour profile.</exception>
    public static void Collect(byte[] file, IReadOnlyList<ByteRange> pieces, List<PhotoWrite> writes)
    {
        var profile = pieces.SelectMany(p => file[p.Start..p.End]).ToArray();
        List<ByteRange> texts = [new(IdAt, IdAt + IdBytes)];
        List<ByteRange> colours = [];
        foreach (var tag in Tags(profile))
        {
            var type = Encoding.Latin1.GetString(profile, tag.Start, 4);
            if (!TextTypes.Contains(type))
            {
                colours.Add(tag);
            }
            else if (type == "mluc" && tag.Length >= 16)
            {
                texts.AddRange([new(tag.Start + 8, tag.Start + 12), tag with { Start = tag.Start + 16 }]); // Between them: the size of an entry, which readers check.
            }
            else
            {
                texts.Add(tag with { Start = tag.Start + 8 }); // The type stays, with nothing in it.
            }
        }

        if (texts.Any(t => colours.Any(t.Overlaps)))
        {
            throw Broken();
        }

        writes.AddRange(texts.SelectMany(t => InFile(t, pieces)).Select(r => new PhotoWrite(r, 0)));
    }

    /// <summary>Where the profile's tags are. Its own size must be the size it has here, or the lengths in it cannot be trusted.</summary>
    private static List<ByteRange> Tags(byte[] profile)
    {
        if (profile.Length < HeaderBytes + 4 || !profile.AsSpan(36, 4).SequenceEqual("acsp"u8))
        {
            throw Broken();
        }

        var size = BinaryPrimitives.ReadUInt32BigEndian(profile);
        var count = BinaryPrimitives.ReadUInt32BigEndian(profile.AsSpan(HeaderBytes));
        var dataAt = HeaderBytes + 4 + (12L * count);
        if (size > profile.Length || count > MaxTags || dataAt > size || profile.AsSpan((int)size).ContainsAnyExcept((byte)0))
        {
            throw Broken();
        }

        List<ByteRange> tags = [];
        for (var i = 0; i < count; i++)
        {
            var entry = profile.AsSpan(HeaderBytes + 4 + (12 * i), 12);
            long start = BinaryPrimitives.ReadUInt32BigEndian(entry[4..]);
            var end = start + BinaryPrimitives.ReadUInt32BigEndian(entry[8..]);
            if (start < dataAt || end < start + 8 || end > size)
            {
                throw Broken();
            }

            tags.Add(new((int)start, (int)end));
        }

        return tags;
    }

    /// <summary>A range of the profile as ranges of the file.</summary>
    private static IEnumerable<ByteRange> InFile(ByteRange range, IReadOnlyList<ByteRange> pieces)
    {
        var at = 0;
        foreach (var piece in pieces)
        {
            var part = new ByteRange(Math.Max(range.Start, at), Math.Min(range.End, at + piece.Length));
            if (part.Length > 0)
            {
                yield return new(piece.Start + part.Start - at, piece.Start + part.End - at);
            }

            at += piece.Length;
        }
    }

    private static InvalidDataException Broken() => new("The photo's colour profile cannot be read.");
}
