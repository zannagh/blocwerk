// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>Which entry names a result zip may carry, and its limits (<c>docs/scan-processing.md</c>).</summary>
public static class ScanResultNames
{
    /// <summary>The largest result zip taken, as uploaded.</summary>
    public const long MaxZipBytes = 2L * 1024 * 1024 * 1024;

    /// <summary>The most the files of a result may take unpacked.</summary>
    public const long MaxUnpackedBytes = 6L * 1024 * 1024 * 1024;

    public const int MaxEntries = 20_000;

    public const int MaxNameLength = 512;

    /// <summary>Optional copies of the job's bundle in a result packed by hand; checked, not unpacked.</summary>
    public static readonly string[] BundleCopies = [ScanJobDocument.FileName, ScanJobDocument.ModelFile];

    private static readonly string[] Folders = ["ortho", "photos", "place", "web", "mesh", "viewer", "cloud"];

    private static readonly string[] TopFiles = [ScanResultDocument.FileName, "poses.json", .. BundleCopies];

    /// <summary>The reason <paramref name="name"/> is not taken, or null when it is.</summary>
    public static string? Refusal(string name)
    {
        if (name.Length is 0 or > MaxNameLength || name.Contains('\\') || name.Contains(':') || name.StartsWith('/'))
        {
            return $"The entry {name} has a name the result may not use.";
        }

        var parts = name.Split('/');
        if (parts.Any(p => p is "" or "." or ".."))
        {
            return $"The entry {name} has a name the result may not use.";
        }

        return parts.Length == 1 ? (TopFiles.Contains(name) ? null : $"The entry {name} is not part of a scan result.")
            : Folders.Contains(parts[0]) ? null
            : $"The entry {name} is not in a folder a scan result may have.";
    }
}
