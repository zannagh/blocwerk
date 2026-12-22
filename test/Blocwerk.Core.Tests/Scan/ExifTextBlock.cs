// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>Writes an EXIF block of texts: the first block, the camera's own behind it, then the thumbnail's.</summary>
internal sealed class ExifTextBlock(bool little)
{
    private const ushort ExifPointer = 0x8769;

    public byte[] Build((ushort Tag, string Text)[] first, (ushort Tag, string Text)[] exif, (ushort Tag, string Text)[] thumbnail)
    {
        var exifAt = 8 + Size(first.Length + 1);
        var thumbnailAt = exifAt + Size(exif.Length);
        List<byte> texts = [];
        var textsAt = thumbnailAt + Size(thumbnail.Length);
        byte[] head = little ? [.. "II*\0"u8, .. U32(8)] : [.. "MM\0*"u8, .. U32(8)];
        byte[] pointer = [.. U16(ExifPointer), .. U16(4), .. U32(1), .. U32(exifAt)];
        return
        [
            .. head,
            .. Block(first, pointer, thumbnailAt, texts, textsAt),
            .. Block(exif, [], 0, texts, textsAt),
            .. Block(thumbnail, [], 0, texts, textsAt),
            .. texts,
        ];
    }

    private static int Size(int entries) => 2 + (entries * 12) + 4;

    private byte[] Block((ushort Tag, string Text)[] entries, byte[] last, int next, List<byte> texts, int textsAt)
    {
        List<byte> block = [.. U16(entries.Length + (last.Length / 12))];
        foreach (var (tag, text) in entries)
        {
            byte[] value = [.. Encoding.ASCII.GetBytes(text), 0];
            block.AddRange([.. U16(tag), .. U16(2), .. U32(value.Length)]);
            if (value.Length <= 4)
            {
                block.AddRange([.. value, .. new byte[4 - value.Length]]);
                continue;
            }

            block.AddRange(U32(textsAt + texts.Count));
            texts.AddRange(value);
        }

        return [.. block, .. last, .. U32(next)];
    }

    private byte[] U16(int value) => little ? [(byte)value, (byte)(value >> 8)] : [(byte)(value >> 8), (byte)value];

    private byte[] U32(int value)
    {
        var bytes = BitConverter.GetBytes(value);
        if (BitConverter.IsLittleEndian != little)
        {
            Array.Reverse(bytes);
        }

        return bytes;
    }
}
