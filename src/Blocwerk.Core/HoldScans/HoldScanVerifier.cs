// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;

namespace Blocwerk.Core.HoldScans;

/// <summary>Checks a record against what is stored.</summary>
internal static class HoldScanVerifier
{
    /// <summary>
    /// True only when the record names the scan and only a scan's files, each once, and every one of them is there with
    /// the size and hash it says, adding up to its total.
    /// </summary>
    public static async Task<bool> MatchesAsync(IHoldScanStore store, Guid folder, HoldScanRecord record, CancellationToken ct)
    {
        var seen = new HashSet<HoldScanFile>();
        var total = 0L;
        foreach (var named in record.Files)
        {
            if (named is null || !HoldScanFileNames.TryParse(named.Name, out var file) || !seen.Add(file)
                || named.Bytes < 0 || named.Bytes > record.Bytes - total
                || await store.SizeAsync(folder, file, ct) != named.Bytes
                || !await HashesToAsync(store, folder, file, named.Sha256, ct))
            {
                return false;
            }

            total += named.Bytes;
        }

        return seen.Contains(HoldScanFile.Scan) && total == record.Bytes;
    }

    private static async Task<bool> HashesToAsync(
        IHoldScanStore store, Guid folder, HoldScanFile file, string? sha256, CancellationToken ct)
    {
        await using var content = await store.OpenReadAsync(folder, file, 0, ct);
        return content is not null
            && string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(content, ct)), sha256, StringComparison.OrdinalIgnoreCase);
    }
}
