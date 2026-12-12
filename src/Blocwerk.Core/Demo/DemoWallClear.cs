// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Demo;

/// <summary>
/// Empties a demo wall for a refresh in place: everything a copy adds (<see cref="DemoWallCopyPlan.Copied"/> but the wall
/// row itself) goes, children first, and so do the made-up climbers the old content named, which hang off no wall once
/// it is gone. The wall row, its owner, its share token and its feed stay, so readers keep their link and catch up.
/// </summary>
/// <remarks>
/// Bulk deletes the feed interceptor does not see, so the clear appends the one <c>wall.resync</c> that tells readers to
/// reload, in the refresh's transaction. It does not depend on the refill: an emptied source adds no rows at all.
/// </remarks>
internal static class DemoWallClear
{
    /// <summary>Removes the demo's copied content and its old pseudonyms.</summary>
    /// <param name="db">The refresh's context, in its transaction.</param>
    /// <param name="demoId">The demo wall.</param>
    /// <param name="ownerId">The demo owner, who stays.</param>
    /// <param name="logger">Where a failed feed append is logged.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many pseudonyms went.</returns>
    public static Task<int> ClearAsync(BlocwerkDbContext db, Guid demoId, Guid ownerId, ILogger logger, CancellationToken ct) =>
        FeedBulkWrite.RunAsync(
            db,
            "demo-clear",
            () => DeleteAsync(db, demoId, ownerId, ct),
            _ => [FeedRows.Resync(demoId, DemoWallCopy.ResyncReason, actorUserId: null, DateTimeOffset.UtcNow)],
            logger,
            ct);

    private static async Task<int> DeleteAsync(BlocwerkDbContext db, Guid demoId, Guid ownerId, CancellationToken ct)
    {
        var pseudonyms = await PseudonymsAsync(db, demoId, ownerId, ct);
        await ClearBouldersAsync(db, demoId, ct);
        await ClearScanAsync(db, demoId, ct);
        await db.HoldLinks.Where(l => l.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.Holds.Where(h => h.WallId == demoId).ExecuteUpdateAsync(s => s.SetProperty(h => h.StackedOnHoldId, (Guid?)null), ct);
        await db.Holds.Where(h => h.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallPanels.Where(p => p.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallSegments.Where(s => s.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallStyles.Where(s => s.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallHoldTypes.Where(t => t.WallId == demoId).ExecuteDeleteAsync(ct);
        return await db.Users.IgnoreQueryFilters()
            .Where(u => pseudonyms.Contains(u.Id) && !db.Walls.IgnoreQueryFilters().Any(w => w.OwnerId == u.Id))
            .ExecuteDeleteAsync(ct);
    }

    /// <summary>The demo accounts the demo's rows name, but its owner.</summary>
    private static Task<List<Guid>> PseudonymsAsync(BlocwerkDbContext db, Guid demoId, Guid ownerId, CancellationToken ct) =>
        db.Users.IgnoreQueryFilters()
            .Where(u => u.Id != ownerId && u.Identifier.StartsWith(DemoUsers.IdentifierPrefix))
            .Where(u => db.Boulders.Any(b => b.WallId == demoId && b.CreatedByUserId == u.Id)
                        || db.BoulderSetters.Any(s => s.Boulder.WallId == demoId && s.UserId == u.Id)
                        || db.Attempts.Any(a => a.Boulder.WallId == demoId && a.UserId == u.Id)
                        || db.BoulderRatings.Any(r => r.Boulder.WallId == demoId && r.UserId == u.Id))
            .Select(u => u.Id)
            .ToListAsync(ct);

    private static async Task ClearBouldersAsync(BlocwerkDbContext db, Guid demoId, CancellationToken ct)
    {
        await db.Attempts.Where(a => a.Boulder.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.BoulderRatings.Where(r => r.Boulder.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.BoulderSetters.Where(s => s.Boulder.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.BoulderHolds.Where(h => h.Boulder.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.Boulders.Where(b => b.WallId == demoId).ExecuteUpdateAsync(s => s.SetProperty(b => b.ParentBoulderId, (Guid?)null), ct);
        await db.Boulders.Where(b => b.WallId == demoId).ExecuteDeleteAsync(ct);
    }

    private static async Task ClearScanAsync(BlocwerkDbContext db, Guid demoId, CancellationToken ct)
    {
        await db.WallScanFiles.Where(f => (f.Zoom != null && f.Zoom.Panel.WallId == demoId)
                                          || (f.Mesh != null && f.Mesh.GeometryModel.WallId == demoId)).ExecuteDeleteAsync(ct);
        await db.WallScanZooms.Where(z => z.Panel.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallScanMeshes.Where(m => m.GeometryModel.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallGeometryTextures.Where(t => t.GeometryModel.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallGeometrySplats.Where(s => s.GeometryModel.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallGeometryModels.Where(m => m.WallId == demoId).ExecuteDeleteAsync(ct);
    }
}
