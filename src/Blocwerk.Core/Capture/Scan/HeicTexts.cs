// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Finds what else can name a person in a HEIC, apart from its EXIF and XMP: data items that are no picture (an iPhone's says
/// how much of the picture is people), the items' names, descriptions, the colour profiles' texts, and every box the picture
/// does not need (a motion photo's video, a maker's own).
/// </summary>
internal static class HeicTexts
{
    /// <summary>The boxes of the file that hold the picture and its index.</summary>
    private static readonly HashSet<string> Needed = ["ftyp", "meta", "mdat"];

    /// <summary>The boxes of the index that never belong to the picture; any other could, so it stays.</summary>
    private static readonly HashSet<string> NotNeededInIndex = ["free", "skip", "udta", "uuid"];

    /// <summary>Collects what goes.</summary>
    /// <param name="file">The photo.</param>
    /// <param name="items">Its items (<see cref="HeifIndex"/>).</param>
    /// <param name="structure">The bytes of its structure.</param>
    /// <param name="writes">Where the finds go.</param>
    public static void Collect(byte[] file, List<HeifItem> items, List<ByteRange> structure, List<PhotoWrite> writes)
    {
        var boxes = HeifBoxes.Whole(file, 0, file.Length);
        if (boxes.Count(b => b.Type == "meta") != 1)
        {
            throw new InvalidDataException("The HEIC file has more than one index."); // Only the first is read; names in another would stay.
        }

        var index = boxes.Single(b => b.Type == "meta");
        var inIndex = HeifBoxes.Whole(file, index.Payload + 4, index.End);
        List<HeifNamedBox> data = [.. boxes.Where(b => b.Type == "mdat"), .. inIndex.Where(b => b.Type == "idat")];
        EnsureItemsLieInData(items, data);
        var starts = items.SelectMany(i => i.Extents ?? []).Select(e => e.Start).ToHashSet();
        writes.AddRange(items.Where(i => i.Name.Length > 0).Select(i => new PhotoWrite(i.Name, (byte)' ')));
        foreach (var item in items.Where(i => i.IsOtherData))
        {
            var others = items.Where(i => !i.IsOtherData).SelectMany(i => i.Extents ?? []).Concat(structure);
            if (item.Extents is not { } extents || others.Any(o => extents.Any(o.Overlaps)) || !extents.All(e => EndsWhereItShould(file, e, starts, data)))
            {
                throw new InvalidDataException("The HEIC file's data does not lie where its index says.");
            }

            writes.AddRange(extents.Select(e => new PhotoWrite(e, 0)));
        }

        foreach (var box in boxes.Where(b => !Needed.Contains(b.Type)))
        {
            Drop(box, writes);
        }

        InIndex(file, inIndex, writes);
    }

    /// <summary>
    /// Every item, the pictures too, must lie in the file's data boxes. Else a length or a place is wrong, and a box that looks
    /// unneeded could hold the picture.
    /// </summary>
    private static void EnsureItemsLieInData(List<HeifItem> items, List<HeifNamedBox> data)
    {
        if (items.SelectMany(i => i.Extents ?? []).Any(e => !data.Any(d => d.Payload <= e.Start && e.End <= d.End)))
        {
            throw new InvalidDataException("The HEIC file's items do not lie in its data.");
        }
    }

    /// <summary>
    /// Whether another item or the end of the data follows, with nothing but zeros between. When the index places the picture
    /// wrongly too, a length that reaches into it does not show as an overlap; this does.
    /// </summary>
    private static bool EndsWhereItShould(byte[] file, ByteRange item, HashSet<int> starts, List<HeifNamedBox> data)
    {
        var end = data.First(d => d.Payload <= item.Start && item.End <= d.End).End;
        var at = item.End;
        while (at < end && !starts.Contains(at) && file[at] == 0)
        {
            at++;
        }

        return at == end || starts.Contains(at);
    }

    private static void InIndex(byte[] file, List<HeifNamedBox> boxes, List<PhotoWrite> writes)
    {
        foreach (var box in boxes)
        {
            if (NotNeededInIndex.Contains(box.Type))
            {
                Drop(box, writes);
            }
            else if (box.Type == "hdlr" && box.End > box.Payload + 24)
            {
                var name = file.AsSpan(box.Payload + 24, box.End - box.Payload - 24);
                var length = name.IndexOf((byte)0);
                writes.Add(new(new(box.Payload + 24, length < 0 ? box.End : box.Payload + 24 + length), 0));
            }
            else if (box.Type == "iprp")
            {
                foreach (var list in HeifBoxes.Whole(file, box.Payload, box.End).Where(b => b.Type == "ipco"))
                {
                    Properties(file, HeifBoxes.Whole(file, list.Payload, list.End), writes);
                }
            }
        }
    }

    private static void Properties(byte[] file, List<HeifNamedBox> properties, List<PhotoWrite> writes)
    {
        foreach (var property in properties.Where(p => p.End - p.Payload > 4))
        {
            var content = new ByteRange(property.Payload + 4, property.End);
            if (property.Type is "udes" or "altt")
            {
                writes.Add(new(content, 0)); // A person's description of the picture; the 4 bytes before it are its version.
            }
            else if (property.Type == "colr" && Encoding.Latin1.GetString(file, property.Payload, 4) is "prof" or "rICC")
            {
                IccTexts.Collect(file, [content], writes);
            }
        }
    }

    /// <summary>Empties a box and makes it one that every reader skips.</summary>
    private static void Drop(HeifNamedBox box, List<PhotoWrite> writes)
    {
        writes.Add(new(new(box.Payload, box.End), 0));
        writes.AddRange("free".Select((c, i) => new PhotoWrite(new(box.Start + 4 + i, box.Start + 5 + i), (byte)c)));
    }
}
