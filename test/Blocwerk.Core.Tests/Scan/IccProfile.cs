// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>Builds a colour profile called after a person, with colour tags of a known and an unknown kind.</summary>
internal static class IccProfile
{
    /// <summary>What the colours are computed with; none of it may change.</summary>
    public static readonly byte[] Colours = [.. "XYZ "u8, 0, 0, 0, 0, 0, 0, 0xF6, 0xD6, 0, 1, 0, 0, 0, 0, 0xD3, 0x2D];

    /// <summary>A kind of tag no standard knows, as phones add them for HDR.</summary>
    public static readonly byte[] Unknown = [.. "hdgm"u8, 0, 0, 0, 0, 1, 2, 3, 4];

    /// <summary>The profile: a description and a copyright with a name in them, a screen's serial number, and the colours.</summary>
    /// <returns>The bytes.</returns>
    public static byte[] Build()
    {
        var name = Encoding.BigEndianUnicode.GetBytes("Alices screen");
        return Build(
            ("desc", [.. "mluc"u8, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 12, .. "enUS"u8, 0, 0, 0, (byte)name.Length, 0, 0, 0, 28, .. name, 0, 0]),
            ("wtpt", Colours),
            ("cprt", [.. "text"u8, 0, 0, 0, 0, .. "By Alice\0\0\0\0"u8]),
            ("mmod", [.. "mmod"u8, 0, 0, 0, 0, .. "Serial 4711\0"u8]),
            ("hdgm", Unknown));
    }

    /// <summary>A profile with these tags.</summary>
    /// <param name="tags">Name and content.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Build(params (string Name, byte[] Bytes)[] tags)
    {
        var start = 132 + (12 * tags.Length);
        var profile = new byte[start + tags.Sum(t => t.Bytes.Length)];
        BinaryPrimitives.WriteInt32BigEndian(profile, profile.Length);
        "acsp"u8.CopyTo(profile.AsSpan(36));
        profile.AsSpan(84, 16).Fill(0xEE); // Its checksum.
        BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(128), tags.Length);
        for (var i = 0; i < tags.Length; i++)
        {
            var entry = profile.AsSpan(132 + (12 * i));
            Encoding.ASCII.GetBytes(tags[i].Name).CopyTo(entry);
            BinaryPrimitives.WriteInt32BigEndian(entry[4..], start);
            BinaryPrimitives.WriteInt32BigEndian(entry[8..], tags[i].Bytes.Length);
            tags[i].Bytes.CopyTo(profile, start);
            start += tags[i].Bytes.Length;
        }

        return profile;
    }
}
