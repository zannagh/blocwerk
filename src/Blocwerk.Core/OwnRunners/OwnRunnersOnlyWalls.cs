// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.OwnRunners;

/// <summary>
/// The walls that only use their own runners: the wall says so itself, or its gym does. No photo of such a wall is searched,
/// outlined, measured or turned into 3D by this server or by anybody else's runner.
/// </summary>
public static class OwnRunnersOnlyWalls
{
    public static IQueryable<Guid> In(BlocwerkDbContext db) =>
        db.Walls.IgnoreQueryFilters()
            .Where(w => w.OnlyOwnRunners || db.Gyms.IgnoreQueryFilters().Any(g => g.Id == w.GymId && g.OnlyOwnRunners)
                        || (w.IsDemo && db.Walls.IgnoreQueryFilters().Any(s => s.Id == w.DemoSourceWallId
                            && (s.OnlyOwnRunners || db.Gyms.IgnoreQueryFilters().Any(g => g.Id == s.GymId && g.OnlyOwnRunners)))))
            .Select(w => w.Id);

    /// <summary>Whether the wall only uses its own runners.</summary>
    public static Task<bool> AppliesAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default) =>
        In(db).AnyAsync(id => id == wallId, ct);

    /// <summary>Whether the capture's wall only uses its own runners.</summary>
    public static Task<bool> AppliesToCaptureAsync(BlocwerkDbContext db, Guid captureId, CancellationToken ct = default) =>
        db.WallCaptures.IgnoreQueryFilters().AnyAsync(c => c.Id == captureId && In(db).Contains(c.WallId), ct);

    /// <summary>Whether the refresh's wall only uses its own runners.</summary>
    public static Task<bool> AppliesToRefreshAsync(BlocwerkDbContext db, Guid refreshId, CancellationToken ct = default) =>
        db.WallRefreshes.IgnoreQueryFilters().AnyAsync(r => r.Id == refreshId && In(db).Contains(r.WallId), ct);

    /// <summary>
    /// Refuses an update from new photos for a wall with the switch that has live holds: finding old holds again (the carry
    /// match) is work no runner can be given. A first setup has nothing to find, and a wall that starts over matches nothing:
    /// neither is asked here or refused.
    /// </summary>
    /// <exception cref="OwnRunnersOnlyException">The wall cannot be updated.</exception>
    public static async Task EnsureMayUpdateAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default)
    {
        if (await HasHoldsToFindAsync(db, wallId, ct))
        {
            throw new OwnRunnersOnlyException(OwnRunnersOnlyException.NoWallUpdate);
        }
    }

    /// <summary>Whether the wall has the switch and live holds an update would have to find again.</summary>
    public static async Task<bool> HasHoldsToFindAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default)
    {
        return await AppliesAsync(db, wallId, ct) && await HasLiveHoldsAsync(db, wallId, ct);
    }

    /// <summary>Whether the wall has holds on its live photos.</summary>
    public static async Task<bool> HasLiveHoldsAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default)
    {
        var generation = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.CurrentGeneration).FirstAsync(ct);
        var panels = await db.WallPanels.IgnoreQueryFilters().AsNoTracking().Where(p => p.WallId == wallId && p.Photo != null)
            .Select(p => new { p.Id, p.Col, p.Row, p.Generation }).ToListAsync(ct);

        // The live panels as LiveWallHolds has them: the newest with a photo at each place.
        var live = panels.GroupBy(p => (p.Col, p.Row))
            .Select(g => g.OrderByDescending(p => p.Generation).ThenBy(p => p.Id).First().Id)
            .ToList();
        return await LiveWallHolds.Query(db, wallId, generation, live).IgnoreQueryFilters().AnyAsync(ct);
    }
}
