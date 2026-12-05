// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// The names a package file may have: one of six folders and a plain file name, so a name can never leave the scan's
/// folder on disk (<c>video/seg0-000.mov</c>, <c>depth/d000123.png</c>, <c>confidence/d000123.png</c>,
/// <c>mesh/arkit.ply</c>, <c>raw/imu-gyro.csv</c>, <c>photos/p01.heic</c>). A raw stream may have any short extension
/// but <c>part</c> (the suffix of an unfinished upload). Extensions are lower case, except a photo's, which may be in any
/// case (<c>photos/IMG_5230.HEIC</c>, as the iPhone names them). The pattern ends with <c>\z</c>, not <c>$</c>: <c>$</c>
/// also matches before a final newline, which would let <c>mesh/arkit.ply\n</c> through as a name.
/// </summary>
public static partial class ScanFileNames
{
    /// <summary>The kind of a package file name, or <see cref="ScanFileKind.Invalid"/>.</summary>
    public static ScanFileKind KindOf(string? name)
    {
        if (name is null || Pattern().Match(name) is not { Success: true } match)
        {
            return ScanFileKind.Invalid;
        }

        var ext = match.Groups["ext"].Value;
        var lower = ext.ToLowerInvariant();
        if (lower != ext && match.Groups["dir"].Value != "photos")
        {
            return ScanFileKind.Invalid;
        }

        return (match.Groups["dir"].Value, lower) switch
        {
            ("video", "mov" or "mp4") => ScanFileKind.Video,
            ("depth", "png") => ScanFileKind.Depth,
            ("confidence", "png") => ScanFileKind.Confidence,
            ("mesh", "ply") => ScanFileKind.Mesh,
            ("raw", not "part") => ScanFileKind.Raw,
            ("photos", "heic" or "jpg" or "jpeg") => ScanFileKind.Photo,
            _ => ScanFileKind.Invalid,
        };
    }

    [GeneratedRegex("^(?<dir>video|depth|confidence|mesh|raw|photos)/[A-Za-z0-9_-]{1,64}\\.(?<ext>[A-Za-z0-9]{1,8})\\z")]
    private static partial Regex Pattern();
}
