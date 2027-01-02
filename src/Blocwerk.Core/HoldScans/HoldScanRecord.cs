// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.HoldScans;

/// <summary>
/// What <c>record.json</c> says: enough to bring back the row of a complete scan and to check its files.
/// <paramref name="Bytes"/> is all of <paramref name="Files"/> together.
/// </summary>
public sealed record HoldScanRecord(
    int Version,
    Guid UserId,
    Guid ScanId,
    string Name,
    string Way,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? CompletedAt,
    long Bytes,
    IReadOnlyList<HoldScanRecordFile> Files)
{
    /// <summary>The hash of a file as the row keeps it, or null when the record does not name the file.</summary>
    public byte[]? HashOf(HoldScanFile file) =>
        Files.FirstOrDefault(f => f.Name == HoldScanFileNames.NameOf(file)) is { } named
            ? Convert.FromHexString(named.Sha256)
            : null;
}
