// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// One piece of a large file, from a <c>Content-Range: bytes start-end/total</c> header (end inclusive, as HTTP has
/// it). A chunk goes into the file's <c>.part</c> at <see cref="Start"/>, which must be what the server holds.
/// </summary>
/// <param name="Start">The first byte.</param>
/// <param name="End">The last byte (inclusive).</param>
/// <param name="Total">The whole file's size.</param>
public sealed partial record ScanChunk(long Start, long End, long Total)
{
    public long Length => End - Start + 1;

    /// <summary>Reads a <c>Content-Range</c> header; false for anything else (no header, <c>*</c>, a wrong order).</summary>
    public static bool TryParse(string? header, out ScanChunk chunk)
    {
        chunk = new ScanChunk(0, -1, 0);
        if (header is null || Pattern().Match(header.Trim()) is not { Success: true } match)
        {
            return false;
        }

        var start = long.Parse(match.Groups["start"].Value, CultureInfo.InvariantCulture);
        var end = long.Parse(match.Groups["end"].Value, CultureInfo.InvariantCulture);
        var total = long.Parse(match.Groups["total"].Value, CultureInfo.InvariantCulture);
        if (end < start || end >= total)
        {
            return false;
        }

        chunk = new ScanChunk(start, end, total);
        return true;
    }

    [GeneratedRegex(@"^bytes (?<start>\d{1,15})-(?<end>\d{1,15})/(?<total>\d{1,15})\z")]
    private static partial Regex Pattern();
}
