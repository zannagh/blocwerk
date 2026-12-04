// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.ScanView;

/// <summary>
/// The scan mesh an update brought along (<see cref="WallScanMesh.UpdateSessionId"/>), settled when the update closes.
/// Applied: it replaces the model's live mesh. Discarded or taken over: it goes. The zoom tiles need nothing of this: they
/// belong to the staged panels, which go live or are deleted with the update.
/// </summary>
internal static class ScanViewStagedMesh
{
    /// <summary>
    /// Settles <paramref name="session"/>'s mesh in the caller's unit of work: tracked changes only, saved with the update's
    /// own close. The replaced mesh's files lose their rows; the capture sweep deletes them.
    /// </summary>
    /// <param name="db">The context the update closes in.</param>
    /// <param name="session">The session, already given its final status.</param>
    /// <param name="ct">Cancellation.</param>
    public static async Task SettleAsync(BlocwerkDbContext db, WallUpdateSession session, CancellationToken ct)
    {
        var staged = await db.WallScanMeshes.FirstOrDefaultAsync(m => m.UpdateSessionId == session.Id, ct);
        if (staged is null)
        {
            return;
        }

        if (session.Status != WallUpdateSessionStatus.Promoted)
        {
            db.WallScanMeshes.Remove(staged);
            return;
        }

        db.WallScanMeshes.RemoveRange(await db.WallScanMeshes
            .Where(m => m.GeometryModelId == staged.GeometryModelId && m.UpdateSessionId == null)
            .ToListAsync(ct));
        staged.UpdateSessionId = null;
    }
}
