// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.HoldScans;

/// <summary>The names of a scan's files, on disk and in addresses.</summary>
public static class HoldScanFileNames
{
    public static string NameOf(HoldScanFile file) => file switch
    {
        HoldScanFile.Scan => "scan.zip",
        HoldScanFile.ModelUsdz => "model.usdz",
        HoldScanFile.ModelGlb => "model.glb",
        HoldScanFile.Preview => "preview.jpg",
        HoldScanFile.Record => "record.json",
        _ => throw new ArgumentOutOfRangeException(nameof(file), file, "Not a hold scan file."),
    };

    /// <summary>A name from outside: one of the four a client may name, exactly. The record is the server's alone.</summary>
    public static bool TryParse(string? name, out HoldScanFile file)
    {
        foreach (var candidate in new[] { HoldScanFile.Scan, HoldScanFile.ModelUsdz, HoldScanFile.ModelGlb, HoldScanFile.Preview })
        {
            if (string.Equals(name, NameOf(candidate), StringComparison.Ordinal))
            {
                file = candidate;
                return true;
            }
        }

        file = default;
        return false;
    }
}
