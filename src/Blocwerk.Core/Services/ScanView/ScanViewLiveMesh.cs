// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.ScanView;

/// <summary>
/// Which <see cref="WallScanMesh"/> a wall shows: of its active model's meshes, those whose update was applied and is not
/// undone (or that came with no update), the newest. Nothing is switched when an update closes or is undone; the rule
/// reads the update's state, so a staged, discarded or undone mesh never shows and an undo brings the earlier one back.
/// </summary>
internal static class ScanViewLiveMesh
{
    /// <summary>The live mesh's id, or null.</summary>
    /// <param name="db">A context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The id, or null when the wall shows no mesh.</returns>
    public static async Task<Guid?> IdAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var meshes = await db.WallScanMeshes.AsNoTracking()
            .Where(m => m.GeometryModel.WallId == wallId && m.GeometryModel.IsActive)
            .Where(m => m.UpdateSessionId == null
                || (m.UpdateSession!.Status == WallUpdateSessionStatus.Promoted
                    && !db.WallUpdateRecords.Any(r => r.SessionId == m.UpdateSessionId && r.UndoneAt != null)))
            .Select(m => new { m.Id, m.CreatedAt, Applied = m.UpdateSession == null ? null : m.UpdateSession.ClosedAt })
            .ToListAsync(ct);

        // Ordered here: SQLite cannot order by a DateTimeOffset. Equal times fall to the id, compared as PostgreSQL
        // orders a uuid (its text, byte by byte), so the Down migration keeps the same mesh.
        return meshes.OrderByDescending(m => m.Applied ?? m.CreatedAt).ThenByDescending(m => m.CreatedAt)
            .ThenBy(m => IdOrder(m.Id), StringComparer.Ordinal)
            .Select(m => (Guid?)m.Id).FirstOrDefault();
    }

    /// <summary>An id in the order PostgreSQL gives a uuid; the final tiebreak wherever scan imagery is picked.</summary>
    /// <param name="id">The id.</param>
    /// <returns>Its lowercase text.</returns>
    internal static string IdOrder(Guid id) => id.ToString("D");
}
