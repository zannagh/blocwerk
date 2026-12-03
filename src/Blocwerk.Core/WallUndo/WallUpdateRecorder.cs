// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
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
        db.WallUpdateRecords.Add(record);
        return record;
    }

    /// <summary>
    /// Adds the wall as the update left it. Only boulders the update changed are kept. The update is already saved, so a
    /// failure only means it cannot be undone.
    /// </summary>
    public static async Task FinishAsync(BlocwerkDbContext db, WallUpdateRecord record, ILogger logger)
    {
        try
        {
            var panels = (await LiveWallHolds.LoadPanelIdsAsync(db, record.WallId)).ToList();
            var updated = await db.WallPanels
                .Where(p => panels.Contains(p.Id) && p.Generation == record.ToGeneration).Select(p => p.Id).ToListAsync();
            var before = WallState.FromJson(record.BeforeJson);
            var after = await WallStateReader.ReadAsync(db, record.WallId, updated);
            var old = before.Boulders.ToDictionary(b => b.Id);
            var changed = after.Boulders.Where(b => old.TryGetValue(b.Id, out var was) && !was.Same(b)).ToList();
            var ids = changed.Select(b => b.Id).ToHashSet();
            record.BeforeJson = (before with { Boulders = before.Boulders.Where(b => ids.Contains(b.Id)).ToList() }).ToJson();
            record.AfterJson = (after with { Boulders = changed }).ToJson();
            await db.SaveChangesAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "The undo record of the update of wall {WallId} could not be finished; it cannot be undone.", record.WallId);
        }
    }
}
