// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.Scan;

/// <summary>A HEIC file (<see cref="HeicFile"/>) with a name in every place outside of EXIF and XMP that can hold one.</summary>
internal static class HeicTextFile
{
    /// <summary>The file.</summary>
    /// <returns>The bytes.</returns>
    public static byte[] Build()
    {
        byte[] properties =
        [
            .. HeicFile.Box("hvcC", "hvcC settings"u8.ToArray()),
            .. HeicFile.Box("colr", [.. "prof"u8, .. IccProfile.Build()]),
            .. HeicFile.Box("udes", [0, 0, 0, 0, .. "en\0Alice\0Alices room\0Alice,room\0"u8]),
            .. HeicFile.Box("ispe", [0, 0, 0, 0, 0, 0, 0, 9, 0, 0, 0, 9]),
        ];
        byte[] inIndex =
        [
            .. HeicFile.Box("hdlr", [0, 0, 0, 0, 0, 0, 0, 0, .. "pict"u8, .. new byte[12], .. "Alices program\0"u8]),
            .. HeicFile.Box("iprp", HeicFile.Box("ipco", properties)),
            .. HeicFile.Box("udta", "Alice"u8.ToArray()),
        ];
        byte[] before = [.. HeicFile.Box("uuid", [.. new byte[16], .. "Alice"u8]), .. HeicFile.Box("mpvd", "Alices video"u8.ToArray())];
        return HeicFile.Build(
            HeicFile.Picture, inIndex, before, (HeicFile.NamedData, "Data on Alice"u8.ToArray(), 0), (HeicFile.NamedText, "Text on Alice"u8.ToArray(), 0));
    }
}
