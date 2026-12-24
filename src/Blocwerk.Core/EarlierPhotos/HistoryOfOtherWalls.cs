// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>
/// The change history keeps each picture once for the whole installation. This says whether a wall outside a removal still
/// needs a copy: it has the picture in a row of its own, or its history points at the copy ("Undo crop" reads it there).
/// </summary>
/// <param name="db">The removal's context.</param>
/// <param name="ours">The wall and its demo copies.</param>
/// <param name="ct">Cancellation.</param>
internal sealed partial class HistoryOfOtherWalls(BlocwerkDbContext db, IReadOnlyCollection<Guid> ours, CancellationToken ct)
{
    private static readonly string[] PhotoEntities = [nameof(Wall), nameof(WallPanel), nameof(WallPanelCrop), nameof(WallReset)];

    /// <summary>Whether another wall needs the copy.</summary>
    /// <param name="key">The copy's key, which entries name.</param>
    /// <param name="bytes">Its bytes now; their hash can differ from the key.</param>
    /// <returns>True when it has to stay as it is.</returns>
    public async Task<bool> NeedAsync(string key, byte[] bytes) => await ShowItAsync(bytes) || await PointAtItAsync(key);

    // A row from before the hashes has none yet: its bytes are compared.
    private async Task<bool> ShowItAsync(byte[] bytes)
    {
        var sha = ContentHash.Of(bytes);
        return await db.WallPanels.IgnoreQueryFilters().AnyAsync(
                p => !ours.Contains(p.WallId) && (p.PhotoSha256 == sha || (p.PhotoSha256 == null && p.Photo == bytes)), ct)
            || await db.WallPanelCrops.IgnoreQueryFilters().AnyAsync(
                c => !ours.Contains(c.WallPanel.WallId)
                    && (c.OriginalPhotoSha256 == sha || (c.OriginalPhotoSha256 == null && c.OriginalPhoto == bytes)), ct)
            || await db.WallResets.IgnoreQueryFilters().AnyAsync(
                r => !ours.Contains(r.WallId) && (r.PreviousPhotoSha256 == sha || (r.PreviousPhotoSha256 == null && r.PreviousPhoto == bytes)), ct)
            || await db.Walls.IgnoreQueryFilters().AnyAsync(
                w => !ours.Contains(w.Id) && (w.PhotoSha256 == sha || (w.PhotoSha256 == null && w.Photo == bytes)), ct);
    }

    private async Task<bool> PointAtItAsync(string key)
    {
        var entries = await db.ChangeJournalEntries.AsNoTracking()
            .Where(e => PhotoEntities.Contains(e.EntityType)
                && ((e.BeforeJson != null && e.BeforeJson.Contains(key)) || (e.AfterJson != null && e.AfterJson.Contains(key))))
            .Select(e => new { e.KeyJson, Scope = db.ChangeJournalBatches.Where(b => b.Id == e.BatchId).Select(b => b.ScopeId).FirstOrDefault() })
            .ToListAsync(ct);
        foreach (var entry in entries)
        {
            var ids = GuidText().Matches(entry.KeyJson).Select(m => Guid.Parse(m.Value)).ToList();
            var walls = await WallsOfAsync(ids);

            // A row that is gone by now: the batch says whose it was. Without that nobody can tell, and it counts as this wall's.
            if (walls.Count > 0 ? walls.Exists(w => !ours.Contains(w)) : entry.Scope is { } scope && !ours.Contains(scope))
            {
                return true;
            }
        }

        return false;
    }

    // A crop's key is its panel's id.
    private Task<List<Guid>> WallsOfAsync(List<Guid> ids) =>
        db.WallPanels.IgnoreQueryFilters().Where(p => ids.Contains(p.Id)).Select(p => p.WallId)
            .Concat(db.WallResets.IgnoreQueryFilters().Where(r => ids.Contains(r.Id)).Select(r => r.WallId))
            .Concat(db.Walls.IgnoreQueryFilters().Where(w => ids.Contains(w.Id)).Select(w => w.Id))
            .ToListAsync(ct);

    [GeneratedRegex("[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidText();
}
