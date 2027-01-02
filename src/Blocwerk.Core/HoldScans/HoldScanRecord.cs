// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.HoldScans;

/// <summary>What <c>record.json</c> says: enough to bring back the row of a complete scan. Hashes are hex.</summary>
public sealed record HoldScanRecord(
    int Version,
    Guid UserId,
    Guid ScanId,
    string Name,
    string Way,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? CompletedAt,
    long Bytes,
    string Sha256,
    string? ModelSha256,
    string? PreviewSha256);
