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
/// Copied ticks carry no activity, but the start-up backfill groups them into ones of their own; those go with the ticks,
/// as a pseudonym with an activity left could not be deleted.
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
        var activities = await db.Attempts.Where(a => a.Boulder.WallId == demoId && a.ActivityId != null)
            .Select(a => a.ActivityId!.Value).Distinct().ToListAsync(ct);
        await ClearBouldersAsync(db, demoId, ct);
        await ClearActivitiesAsync(db, demoId, activities, ct);
        await ClearScanAsync(db, demoId, ct);
        await db.HoldLinks.Where(l => l.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.Holds.Where(h => h.WallId == demoId).ExecuteUpdateAsync(s => s.SetProperty(h => h.StackedOnHoldId, (Guid?)null), ct);
        await db.Holds.Where(h => h.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallPanels.Where(p => p.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallSegments.Where(s => s.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallStyles.Where(s => s.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallHoldTypes.Where(t => t.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.WallHoldProducts.Where(o => o.WallId == demoId).ExecuteDeleteAsync(ct);
        await db.HoldProductModels.Where(m => m.WallId == demoId).ExecuteDeleteAsync(ct);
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

    /// <summary>
    /// The activities the demo's ticks were grouped into, once no event names them any more. The Ghost's ticks on the demo
    /// can share one with its ticks elsewhere: that one stays, and takes the wall of its earliest tick left (the lowest id
    /// among ticks at the same time; none, as a deleted wall would leave it) in place of the demo.
    /// </summary>
    private static async Task ClearActivitiesAsync(BlocwerkDbContext db, Guid demoId, List<Guid> activities, CancellationToken ct)
    {
        await db.Activities.Where(x => activities.Contains(x.Id)
                                       && !db.Attempts.Any(a => a.ActivityId == x.Id)
                                       && !db.HangboardSessions.Any(h => h.ActivityId == x.Id)
                                       && !db.PullupSessions.Any(p => p.ActivityId == x.Id)
                                       && !db.ExternalAscents.Any(e => e.ActivityId == x.Id)
                                       && !db.GymAscents.Any(g => g.ActivityId == x.Id)
                                       && !db.ClimbingSessions.Any(c => c.ActivityId == x.Id))
            .ExecuteDeleteAsync(ct);
        await db.Activities.Where(x => activities.Contains(x.Id) && x.WallId == demoId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(
                    x => x.WallId,
                    x => db.Attempts.Where(a => a.ActivityId == x.Id).OrderBy(a => a.Timestamp).ThenBy(a => a.Id)
                        .Select(a => (Guid?)a.Boulder.WallId).FirstOrDefault()),
                ct);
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
