// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallUndo;

/// <summary>Which 3D model a wall shows after an undo.</summary>
/// <param name="Kind">What happens.</param>
/// <param name="ShownModelId">The model shown afterwards, or null.</param>
public sealed record WallUndoModel(WallUndoModelKind Kind, Guid? ShownModelId)
{
    /// <summary>Photos up to this long before the update are taken as the same visit: hiding a model is safe, a wrong one is not.</summary>
    public static readonly TimeSpan SameVisit = TimeSpan.FromDays(1);

    internal static async Task<WallUndoModel> PlanAsync(BlocwerkDbContext db, WallUpdateRecord record, CancellationToken ct)
    {
        var models = await db.WallGeometryModels.AsNoTracking().Where(m => m.WallId == record.WallId)
            .Select(m => new { m.Id, m.IsActive, m.CreatedAt, m.DerivedFromModelId, m.RetiredAt, m.FilesRemovedAt }).ToListAsync(ct);
        if (models.FirstOrDefault(m => m.IsActive) is not { } active)
        {
            return new WallUndoModel(WallUndoModelKind.Unchanged, null);
        }

        var own = record.SessionId is { } session
            ? await db.WallRefreshes.AsNoTracking().Where(r => r.UpdateSessionId == session).Select(r => r.CaptureId).FirstOrDefaultAsync(ct)
            : null;
        var parents = models.ToDictionary(m => m.Id, m => m.DerivedFromModelId);

        // A scan update was processed with a model the wall already had: that one and its corrections are never the
        // update's, however recent they are.
        var scanned = await db.WallUpdateSessions.AsNoTracking()
            .Where(s => s.Id == record.SessionId).Select(s => s.ScanModelId).FirstOrDefaultAsync(ct);
        Guid? before = scanned is { } scan && parents.ContainsKey(scan) ? ModelFamily.Root(parents, scan) : null;
        var dates = models.ToDictionary(m => m.Id, m => m.CreatedAt);
        var captures = (await db.WallCaptures.AsNoTracking().Where(c => c.WallId == record.WallId && c.GeometryModelId != null)
                .Select(c => new { c.Id, c.CreatedAt, Model = c.GeometryModelId!.Value }).ToListAsync(ct))
            .ToLookup(c => ModelFamily.Root(parents, c.Model));

        bool OfUndone(Guid id)
        {
            var root = ModelFamily.Root(parents, id);
            if (root == before)
            {
                return false;
            }

            var made = captures[root].ToList();
            if (own is not null && made.Any(c => c.Id == own))
            {
                return true;
            }

            var photos = made.Count > 0 ? made.Min(c => c.CreatedAt) : dates.GetValueOrDefault(root, dates[id]);
            return photos > record.StartedAt - SameVisit;
        }

        if (!OfUndone(active.Id))
        {
            return new WallUndoModel(WallUndoModelKind.Unchanged, active.Id);
        }

        var candidates = models
            .Where(m => m.RetiredAt is not null && m.FilesRemovedAt is null && !OfUndone(m.Id))
            .OrderByDescending(m => m.Id == record.ModelId)
            .ThenByDescending(m => m.RetiredAt);
        foreach (var candidate in candidates)
        {
            if (await IsReadableAsync(db, candidate.Id, ct))
            {
                return new WallUndoModel(WallUndoModelKind.Earlier, candidate.Id);
            }
        }

        return new WallUndoModel(WallUndoModelKind.Hidden, null);
    }

    /// <summary>A model that no longer parses cannot be shown.</summary>
    private static async Task<bool> IsReadableAsync(BlocwerkDbContext db, Guid id, CancellationToken ct)
    {
        var json = await db.WallGeometryModels.Where(m => m.Id == id).Select(m => m.Json).FirstAsync(ct);
        try
        {
            WallGeometryDocument.Parse(json);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
