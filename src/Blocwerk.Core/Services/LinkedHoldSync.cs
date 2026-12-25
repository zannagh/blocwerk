// <copyright file="LinkedHoldSync.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// Applies <see cref="LinkedHoldSyncRules"/> to a wall's linked holds. It only changes tracked entities and never saves:
/// the caller saves, inside the journal batch it owns, so the sync and the edit that triggered it revert together.
/// Works on the wall's live holds only (links of replaced ones describe an older photo). A panel the last wall update left
/// out is live at its own, older generation; what it shares with a hold the update called changed ends there
/// (<see cref="LinkedHoldChanges"/>).
/// </summary>
public static class LinkedHoldSync
{
    /// <summary>Bump to make the startup pass run again for every wall.</summary>
    public const int Version = 1;

    /// <summary>
    /// The grid cell that wins explicit conflicts: the wall's setting when that cell still exists, else the centre cell
    /// (col 0, row 0), else the cell closest to the centre.
    /// </summary>
    /// <param name="configured">The wall's setting.</param>
    /// <param name="cells">The wall's panel cells as (col, row).</param>
    /// <returns>The winner cell, or null when the wall has no panels.</returns>
    public static (int Col, int Row)? ResolveWinnerCell((int Col, int Row)? configured, IEnumerable<(int Col, int Row)> cells)
    {
        var all = cells.Distinct().ToList();
        if (configured is { } c && all.Contains(c))
        {
            return c;
        }

        return all
            .OrderBy(p => Math.Abs(p.Col) + Math.Abs(p.Row))
            .ThenBy(p => p.Row)
            .ThenBy(p => p.Col)
            .Select(p => ((int Col, int Row)?)p)
            .FirstOrDefault();
    }

    /// <summary>Reconciles every link group of the wall's live holds, or only the group of one hold.</summary>
    /// <param name="db">The context; changes are left unsaved.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="onlyGroupOf">When set, only the link group containing this hold.</param>
    /// <param name="ct">Cancellation.</param>
    /// <param name="keepLeftOut">
    /// Set by a wall update: the panels it left out give their values to the re-shot ones and are not written themselves.
    /// The undo of the update restores only the panels it re-shot.
    /// </param>
    /// <returns>What changed.</returns>
    public static async Task<HoldSyncReport> ReconcileAsync(
        BlocwerkDbContext db, Guid wallId, Guid? onlyGroupOf = null, CancellationToken ct = default, bool keepLeftOut = false)
    {
        var report = new HoldSyncReport();
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(w => w.Id == wallId, ct);
        if (wall is null)
        {
            return report;
        }

        var links = (await db.HoldLinks.AsNoTracking().Where(l => l.WallId == wallId)
                .Select(l => new { l.HoldAId, l.HoldBId }).ToListAsync(ct))
            .Select(l => new HoldLinkPair(l.HoldAId, l.HoldBId))
            .ToList();
        var linkedIds = links.SelectMany(l => new[] { l.HoldAId, l.HoldBId }).Distinct().ToList();
        var groups = HoldPropertySync.ConnectedComponents(linkedIds, links)
            .Where(g => g.Count >= 2 && (onlyGroupOf is not { } only || g.Contains(only)))
            .ToList();
        if (groups.Count == 0)
        {
            return report;
        }

        var wanted = groups.SelectMany(g => g).ToList();
        var live = LiveWallHolds.Query(db, wallId, wall.CurrentGeneration, await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct));
        var holds = await live
            .Where(h => wanted.Contains(h.Id))
            .ToDictionaryAsync(h => h.Id, ct);

        var position = (await db.WallPanels.AsNoTracking().Where(p => p.WallId == wallId)
                .Select(p => new { p.Id, p.Col, p.Row }).ToListAsync(ct))
            .ToDictionary(p => p.Id, p => (p.Col, p.Row));
        var winner = ResolveWinnerCell(wall.WinnerCell(), position.Values);
        var sizes = holds.Values.Any(h => h.PullDx is not null || h.SqueezeDx is not null)
            ? await LookOver.LookOverFrameSource.SizesAsync(db, [.. holds.Values.Select(h => h.WallPanelId).OfType<Guid>().Distinct()], ct)
            : null;

        var readOnly = keepLeftOut
            ? holds.Values.Where(h => h.Generation != wall.CurrentGeneration).Select(h => h.Id).ToHashSet()
            : null;
        var changes = await LinkedHoldChanges.LoadAsync(db, wallId, holds.Values, ct);
        foreach (var part in groups.SelectMany(g => changes.Split([.. g.Where(holds.ContainsKey).Select(id => holds[id])])))
        {
            LinkedHoldSyncRules.Apply(Order(part, winner, position), report, sizes, readOnly);
        }

        return report;
    }

    /// <summary>
    /// The holds of <paramref name="linkedIds"/> an edit of <paramref name="source"/> reaches, tracked: the live ones that
    /// are the same physical hold still. A source that is not live itself (staged, or of an older photo) reaches those of
    /// its own generation.
    /// </summary>
    /// <param name="db">The context.</param>
    /// <param name="source">The edited hold.</param>
    /// <param name="linkedIds">The holds linked to it, over any number of links.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The holds, without the source.</returns>
    public static async Task<List<Hold>> ReachedByEditAsync(
        BlocwerkDbContext db, Hold source, IReadOnlyCollection<Guid> linkedIds, CancellationToken ct = default)
    {
        // Past the wall's member filter: an owner without a member row edits too.
        var generation = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == source.WallId).Select(w => w.CurrentGeneration).FirstAsync(ct);
        var live = LiveWallHolds.Query(db, source.WallId, generation, await LiveWallHolds.LoadPanelIdsAsync(db, source.WallId, ct));
        if (!await live.AnyAsync(h => h.Id == source.Id, ct))
        {
            return await db.Holds.Where(h => linkedIds.Contains(h.Id) && h.Generation == source.Generation).ToListAsync(ct);
        }

        var linked = await live.Where(h => linkedIds.Contains(h.Id) && h.Id != source.Id).ToListAsync(ct);
        var changes = await LinkedHoldChanges.LoadAsync(db, source.WallId, [source, .. linked], ct);
        return [.. changes.Split([source, .. linked]).Single(part => part.Contains(source)).Where(h => h != source)];
    }

    private static List<Hold> Order(
        IEnumerable<Hold> group, (int Col, int Row)? winner, IReadOnlyDictionary<Guid, (int Col, int Row)> position)
    {
        HoldCentrality Rank(Hold h) => h.WallPanelId is { } p && position.TryGetValue(p, out var pos)
            ? new HoldCentrality(h.Id, pos.Col, pos.Row)
            : new HoldCentrality(h.Id, null, null);

        var byId = group.ToDictionary(h => h.Id);
        return HoldPropertySync.ByCentrality(byId.Values.Select(Rank))
            .Select(c => byId[c.HoldId])
            .OrderBy(h => winner is { } w && h.WallPanelId is { } p && position.TryGetValue(p, out var pos) && pos == w ? 0 : 1)
            .ToList();
    }
}
