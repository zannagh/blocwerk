// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallUndo;

/// <summary>Works out what an undo does, from the record and the wall as it is now. Reads only.</summary>
internal static class WallUndoPlanner
{
    public const string NewPanelMessage =
        "This update added a panel that had no photo before, so there is no earlier version to go back to.";

    public const string RemovedPhotoMessage =
        "A photo from before this update was removed for good, so the update cannot be undone any more.";

    public static async Task<WallUndoPlan> PlanAsync(BlocwerkDbContext db, WallUpdateRecord record, CancellationToken ct)
    {
        var before = WallState.FromJson(record.BeforeJson);
        var after = WallState.FromJson(record.AfterJson!);
        var cells = await CellsAsync(db, record, after, ct);
        var undone = cells.Select(c => c.UndoneId).ToList();
        var now = await WallStateReader.ReadAsync(db, record.WallId, undone, ct);
        var oldHolds = await OldHoldsAsync(db, record, cells, ct);
        var undoneHolds = await db.Holds.AsNoTracking()
            .Where(h => h.WallPanelId != null && undone.Contains(h.WallPanelId.Value)).ToListAsync(ct);
        var lineage = await LineageAsync(db, record, oldHolds, undoneHolds, ct);
        var left = undoneHolds.Where(h => after.Prints.GetValueOrDefault(h.Id) != now.Prints[h.Id]).ToList();
        var back = await HoldsDeletedSinceAsync(db, record, oldHolds, ct);
        var model = await WallUndoModel.PlanAsync(db, record, ct);
        return new WallUndoPlan(
            record, $"{WallStateReader.Version(now)}-{model.Kind}-{model.ShownModelId:N}", cells, oldHolds, Boulders(record, before, after, now, lineage),
            LinkUndo.Resolve(before, after, now, lineage), left, back, model, before);
    }

    private static async Task<List<UndoCell>> CellsAsync(BlocwerkDbContext db, WallUpdateRecord record, WallState after, CancellationToken ct)
    {
        var live = (await LiveWallHolds.LoadPanelIdsAsync(db, record.WallId, ct)).Where(after.Panels.Contains).ToList();
        var panels = await db.WallPanels.AsNoTracking()
            .Where(p => p.WallId == record.WallId && p.Photo != null)
            .Select(p => new { p.Id, p.Col, p.Row, p.Generation, p.PhotoRemovedAt }).ToListAsync(ct);
        var cells = new List<UndoCell>();
        foreach (var panel in panels.Where(p => live.Contains(p.Id)).OrderBy(p => p.Row).ThenBy(p => p.Col))
        {
            var old = panels
                .Where(p => p.Col == panel.Col && p.Row == panel.Row && p.Generation <= record.FromGeneration)
                .OrderByDescending(p => p.Generation).ThenBy(p => p.Id)
                .FirstOrDefault() ?? throw new UserFacingException(NewPanelMessage);
            if (old.PhotoRemovedAt is not null)
            {
                throw new UserFacingException(RemovedPhotoMessage);
            }

            cells.Add(new UndoCell(panel.Id, old.Id, panel.Col, panel.Row));
        }

        return cells;
    }

    private static Task<List<Hold>> OldHoldsAsync(BlocwerkDbContext db, WallUpdateRecord record, List<UndoCell> cells, CancellationToken ct)
    {
        var panels = cells.Select(c => c.OldId).ToList();
        var centre = cells.Any(c => c.IsCentre);
        return db.Holds.AsNoTracking()
            .Where(h => h.WallId == record.WallId
                && ((h.WallPanelId != null && panels.Contains(h.WallPanelId.Value) && h.Generation <= record.FromGeneration)
                    || (centre && h.WallPanelId == null && h.Generation == record.FromGeneration)))
            .ToListAsync(ct);
    }

    private static async Task<UndoLineage> LineageAsync(
        BlocwerkDbContext db, WallUpdateRecord record, List<Hold> oldHolds, List<Hold> undoneHolds, CancellationToken ct)
    {
        var old = oldHolds.Select(h => h.Id).ToHashSet();
        var links = await db.HoldGenerationLinks.AsNoTracking()
            .Where(l => l.WallId == record.WallId && l.ToGeneration == record.ToGeneration && l.OldHoldId != null && l.NewHoldId != null)
            .ToListAsync(ct);
        var successors = links.Where(l => old.Contains(l.OldHoldId!.Value))
            .GroupBy(l => l.OldHoldId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderBy(l => l.CreatedAt).ThenBy(l => l.Id).First().NewHoldId!.Value);
        var existing = await db.Holds.Where(h => h.WallId == record.WallId).Select(h => h.Id).ToListAsync(ct);
        return new UndoLineage(old, undoneHolds.Select(h => h.Id).ToHashSet(), successors, existing.ToHashSet());
    }

    /// <summary>Old holds whose successor was deleted since: the undo brings them back.</summary>
    private static async Task<List<Hold>> HoldsDeletedSinceAsync(
        BlocwerkDbContext db, WallUpdateRecord record, List<Hold> oldHolds, CancellationToken ct)
    {
        var gone = await db.HoldGenerationLinks.AsNoTracking()
            .Where(l => l.WallId == record.WallId && l.ToGeneration == record.ToGeneration && l.OldHoldId != null && l.NewHoldId == null)
            .Select(l => l.OldHoldId!.Value).ToListAsync(ct);
        return oldHolds.Where(h => gone.Contains(h.Id)).ToList();
    }

    private static List<BoulderUndo> Boulders(WallUpdateRecord record, WallState before, WallState after, WallState now, UndoLineage lineage)
    {
        var old = before.Boulders.ToDictionary(b => b.Id);
        var changed = after.Boulders.ToDictionary(b => b.Id);

        // A boulder the update did not touch: only one in use that stands on a hold that goes. One that is archived or
        // historic by now stays where it is.
        bool Involved(BoulderState b) => changed.ContainsKey(b.Id)
            || (!b.Historic && !b.Archived && b.Marks.Any(m => lineage.UndoneHolds.Contains(m.Hold) || lineage.OldHolds.Contains(m.Hold)));
        return now.Boulders.Where(Involved)
            .Select(b => BoulderUndoRules.Resolve(
                old.GetValueOrDefault(b.Id), changed.GetValueOrDefault(b.Id), b, lineage, record.FromGeneration, record.ToGeneration))
            .ToList();
    }
}
