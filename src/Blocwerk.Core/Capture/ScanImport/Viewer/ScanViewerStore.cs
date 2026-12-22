// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>
/// The rows of one viewer import, written in one transaction that first locks the update's session row and finds it still
/// open: an apply or discard that comes first wins and the import is refused; one that comes later waits for it.
/// </summary>
internal static class ScanViewerStore
{
    /// <summary>
    /// Adds <paramref name="rows"/> in place of what an earlier run stored for the same panels and photos and for the same
    /// update's mesh. Returns the stored names of the files that lost their rows and that no other row (a demo copy's) still
    /// names.
    /// </summary>
    /// <param name="db">A context.</param>
    /// <param name="rows">The new rows.</param>
    /// <param name="sessionId">The update they come with.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The replaced files' stored names.</returns>
    /// <exception cref="ScanViewerUpdateClosedException">The update is no longer open.</exception>
    /// <exception cref="UserFacingException">The rows could not be saved.</exception>
    public static async Task<List<string>> ReplaceAsync(BlocwerkDbContext db, List<object> rows, Guid sessionId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // The wall row before the session row, as a promote takes them; and as a demo copy of this wall takes it, so a copy
        // that has read this wall's file rows commits its own before the check below decides a file is no longer named.
        var wallId = await db.WallUpdateSessions.Where(s => s.Id == sessionId).Select(s => s.WallId).FirstOrDefaultAsync(ct);
        await WallVersionLock.TakeAsync(db, wallId, ct);
        await EnsureOpenAsync(db, sessionId, ct);
        var zoomIds = new List<Guid>();
        foreach (var zoom in rows.OfType<WallScanZoom>())
        {
            zoomIds.AddRange(await db.WallScanZooms
                .Where(z => z.PanelId == zoom.PanelId && z.PhotoSha256 == zoom.PhotoSha256).Select(z => z.Id).ToListAsync(ct));
        }

        var meshIds = await db.WallScanMeshes.Where(m => m.UpdateSessionId == sessionId).Select(m => m.Id).ToListAsync(ct);
        var replaced = await db.WallScanFiles
            .Where(f => (f.ZoomId != null && zoomIds.Contains(f.ZoomId.Value)) || (f.MeshId != null && meshIds.Contains(f.MeshId.Value)))
            .Select(f => f.StoredPath)
            .ToListAsync(ct);
        db.RemoveRange(await db.WallScanZooms.Where(z => zoomIds.Contains(z.Id)).ToListAsync(ct));
        db.RemoveRange(await db.WallScanMeshes.Where(m => meshIds.Contains(m.Id)).ToListAsync(ct));
        try
        {
            await db.SaveChangesAsync(ct);
            db.AddRange(rows);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            throw new UserFacingException("The scan's zoom data could not be saved.", ex);
        }

        var unreferenced = await SharedCaptureFiles.UnreferencedScanFilesAsync(db, replaced, ct);
        await transaction.CommitAsync(ct);
        return unreferenced;
    }

    /// <summary>Locks the session row for the transaction (PostgreSQL; SQLite writes one at a time) and checks it is open.</summary>
    private static async Task EnsureOpenAsync(BlocwerkDbContext db, Guid sessionId, CancellationToken ct)
    {
        var open = db.Database.IsNpgsql()
            ? (await db.Database.SqlQuery<Guid>(
                    $"SELECT \"Id\" AS \"Value\" FROM \"WallUpdateSessions\" WHERE \"Id\" = {sessionId} AND \"Status\" = {(int)WallUpdateSessionStatus.Open} FOR UPDATE")
                .ToListAsync(ct)).Count > 0
            : await db.WallUpdateSessions.AsNoTracking().AnyAsync(s => s.Id == sessionId && s.Status == WallUpdateSessionStatus.Open, ct);
        if (!open)
        {
            throw new ScanViewerUpdateClosedException();
        }
    }
}
