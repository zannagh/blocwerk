// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.HoldScans;

/// <summary>Changes to hold scan rows that more than one place makes.</summary>
internal static class HoldScanRows
{
    /// <summary>
    /// Gives the scans up: nothing but the ids stays, and the folder until its files are gone. Done before any file
    /// goes, so that a scan half removed is never restored.
    /// </summary>
    public static Task<int> MarkDeletedAsync(IQueryable<HoldScan> scans, CancellationToken ct)
    {
        DateTimeOffset? now = DateTimeOffset.UtcNow;
        return scans.ExecuteUpdateAsync(
            s => s.SetProperty(x => x.DeletedAt, x => x.Status == HoldScanStatus.Deleted ? x.DeletedAt ?? now : now)
                .SetProperty(x => x.Status, HoldScanStatus.Deleted)
                .SetProperty(x => x.Name, string.Empty)
                .SetProperty(x => x.Way, string.Empty)
                .SetProperty(x => x.Bytes, 0L)
                .SetProperty(x => x.CreatedAt, (DateTimeOffset?)null)
                .SetProperty(x => x.CompletedAt, (DateTimeOffset?)null)
                .SetProperty(x => x.Sha256, (byte[]?)null)
                .SetProperty(x => x.ModelSha256, (byte[]?)null)
                .SetProperty(x => x.PreviewSha256, (byte[]?)null),
            ct);
    }
}
