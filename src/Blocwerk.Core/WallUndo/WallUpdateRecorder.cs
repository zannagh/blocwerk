// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallUndo;

/// <summary>Writes the undo record of a wall update while it is confirmed.</summary>
internal static class WallUpdateRecorder
{
    /// <summary>Adds the record with the wall as it was; the promote's own save commits it.</summary>
    public static async Task<WallUpdateRecord> BeginAsync(BlocwerkDbContext db, Wall wall, Guid userId)
    {
        var session = await WallUpdateSessions.FindOpenAsync(db, wall.Id);
        var refresh = session is null
            ? null
            : await db.WallRefreshes.AsNoTracking().FirstOrDefaultAsync(r => r.UpdateSessionId == session.Id);
        var started = session?.CreatedAt ?? DateTimeOffset.UtcNow;
        var record = new WallUpdateRecord
        {
            WallId = wall.Id,
            SessionId = session?.Id,
            FromGeneration = wall.CurrentGeneration,
            ToGeneration = wall.CurrentGeneration + 1,
            StartedAt = refresh is not null && refresh.CreatedAt < started ? refresh.CreatedAt : started,
            AppliedByUserId = userId,
            ModelId = await db.WallGeometryModels.Where(m => m.WallId == wall.Id && m.IsActive).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(),
            BeforeJson = (await WallStateReader.ReadAsync(db, wall.Id, [])).ToJson(),
        };
        // Left over when an update was reverted another way (the change journal): that version is made anew now.
        db.WallUpdateRecords.RemoveRange(
            await db.WallUpdateRecords.Where(r => r.WallId == wall.Id && r.ToGeneration == record.ToGeneration).ToListAsync());
        db.WallUpdateRecords.Add(record);
        return record;
    }

    /// <summary>
    /// The boulders and links as the promote is about to save them, read from its change tracker: an edit that another
    /// person saves right after the promote is then an edit since, not part of the update. Null when it fails.
    /// </summary>
    public static WallState? Capture(BlocwerkDbContext db, WallUpdateRecord record, ILogger logger)
    {
        try
        {
            var before = WallState.FromJson(record.BeforeJson);
            var rows = db.ChangeTracker.Entries<BoulderHold>().Where(e => e.State != EntityState.Unchanged).ToLookup(e => e.Entity.BoulderId);
            var tracked = db.ChangeTracker.Entries<Boulder>().ToDictionary(e => e.Entity.Id, e => e.Entity);
            var boulders = before.Boulders.Where(b => tracked.ContainsKey(b.Id)).Select(b => After(b, tracked[b.Id], rows[b.Id])).ToList();
            var links = before.Links.GroupBy(l => l.Key()).ToDictionary(g => g.Key, g => g.First());
            foreach (var entry in db.ChangeTracker.Entries<HoldLink>().Where(e => e.Entity.WallId == record.WallId))
            {
                var link = new LinkState(entry.Entity.HoldAId, entry.Entity.HoldBId, entry.Entity.Kind, entry.Entity.CreatedAt);
                if (entry.State == EntityState.Deleted)
                {
                    links.Remove(link.Key());
                }
                else
                {
                    links[link.Key()] = link;
                }
            }

            return before with { Boulders = boulders, Links = [.. links.Values] };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "What the update of wall {WallId} changed could not be recorded; it cannot be undone.", record.WallId);
            return null;
        }
    }

    /// <summary>
    /// Completes the record. Only boulders the update changed are kept. The update is already saved, so a failure only
    /// means it cannot be undone.
    /// </summary>
    public static async Task FinishAsync(BlocwerkDbContext db, WallUpdateRecord record, WallState? captured, ILogger logger)
    {
        if (captured is null)
        {
            return;
        }

        try
        {
            var live = await LiveWallHolds.LoadPanelIdsAsync(db, record.WallId);
            var updated = await db.WallPanels
                .Where(p => live.Contains(p.Id) && p.Generation == record.ToGeneration).Select(p => p.Id).ToListAsync();
            var prints = (await WallStateReader.ReadAsync(db, record.WallId, updated)).Prints;

            // The save itself may have moved a variant family to another parent.
            var parents = db.ChangeTracker.Entries<Boulder>().ToDictionary(e => e.Entity.Id, e => e.Entity.ParentBoulderId);
            var before = WallState.FromJson(record.BeforeJson);
            var old = before.Boulders.ToDictionary(b => b.Id);
            var after = old.Values.Where(b => parents.ContainsKey(b.Id))
                .Select(b => (captured.Boulders.FirstOrDefault(c => c.Id == b.Id) ?? b) with { Parent = parents[b.Id] })
                .Where(b => !old[b.Id].Same(b))
                .ToList();
            var ids = after.Select(b => b.Id).ToHashSet();
            record.BeforeJson = (before with { Boulders = before.Boulders.Where(b => ids.Contains(b.Id)).ToList() }).ToJson();
            record.AfterJson = (captured with { Boulders = after, Panels = updated, Prints = prints }).ToJson();
            await db.SaveChangesAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "The undo record of the update of wall {WallId} could not be finished; it cannot be undone.", record.WallId);
        }
    }

    private static BoulderState After(BoulderState before, Boulder boulder, IEnumerable<EntityEntry<BoulderHold>> rows)
    {
        var marks = before.Marks.ToDictionary(m => m.Hold);
        foreach (var row in rows)
        {
            if (row.State == EntityState.Deleted)
            {
                marks.Remove(row.Entity.HoldId);
            }
            else
            {
                marks[row.Entity.HoldId] = new MarkState(row.Entity.HoldId, row.Entity.Type, row.Entity.Usage);
            }
        }

        return new BoulderState(
            before.Id, boulder.IsHistoric, boulder.IsArchived, boulder.NeedsReview, boulder.Generation, [.. marks.Values], boulder.ParentBoulderId, boulder.LostHold);
    }
}
