// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Retention;

/// <summary>
/// The scan meshes that can never show again: those of a discarded update and of an undone one (an undo is not redone).
/// Their rows go here, their files with the orphan sweep that follows. A mesh an applied update replaced stays: undoing
/// that update shows it again. Server-owned leftovers, so they go also while retention is a dry run.
/// </summary>
internal static class ScanViewRetention
{
    /// <summary>Removes those meshes' rows (their file rows cascade).</summary>
    /// <param name="dbContextFactory">Session-less contexts.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many meshes went.</returns>
    public static async Task<int> RunAsync(RootDbContextFactory dbContextFactory, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var dead = await db.WallScanMeshes
            .Where(m => m.UpdateSessionId != null
                && (m.UpdateSession!.Status == WallUpdateSessionStatus.Discarded
                    || db.WallUpdateRecords.Any(r => r.SessionId == m.UpdateSessionId && r.UndoneAt != null)))
            .ToListAsync(ct);
        db.WallScanMeshes.RemoveRange(dead);
        await db.SaveChangesAsync(ct);
        return dead.Count;
    }
}
