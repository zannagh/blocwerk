// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>
/// Finds the change history's copies of some photos: the photo itself, under its own hash or, when its metadata was removed
/// in place, under an older one; and every other picture its rows ever held, such as an earlier cut. Whether a copy
/// has to stay for another wall is asked before it is changed (<see cref="HistoryOfOtherWalls"/>).
/// </summary>
internal sealed class WallPhotoHistory(BlocwerkDbContext db, WallPhotoRows rows, IReadOnlySet<string> shas, CancellationToken ct)
{
    /// <summary>The keys of the copies.</summary>
    /// <returns>Keys of <see cref="JournalBlob"/> rows, some of which may not exist.</returns>
    public async Task<HashSet<string>> KeysAsync()
    {
        var keys = new HashSet<string>(shas, StringComparer.Ordinal);
        foreach (var id in rows.Panels.Where(p => shas.Contains(p.Sha)).Select(p => p.Id))
        {
            await AddEntriesAsync(keys, id);
            await AddSameBytesAsync(keys, db.WallPanels.IgnoreQueryFilters().Where(p => p.Id == id).Select(p => p.Photo));
            await AddSameBytesAsync(
                keys, db.WallPanelCrops.IgnoreQueryFilters().Where(c => c.WallPanelId == id).Select(c => (byte[]?)c.OriginalPhoto));
        }

        foreach (var id in rows.Resets.Where(r => shas.Contains(r.Sha)).Select(r => r.Id))
        {
            await AddEntriesAsync(keys, id);
            await AddSameBytesAsync(keys, db.WallResets.IgnoreQueryFilters().Where(r => r.Id == id).Select(r => r.PreviousPhoto));
        }

        return keys;
    }

    /// <summary>A crop's key is its panel's id, so one search finds both.</summary>
    private async Task AddEntriesAsync(HashSet<string> keys, Guid id)
    {
        var text = id.ToString();
        var entries = await db.ChangeJournalEntries.AsNoTracking()
            .Where(e => (e.EntityType == nameof(WallPanel) || e.EntityType == nameof(WallPanelCrop) || e.EntityType == nameof(WallReset))
                && e.KeyJson.Contains(text))
            .Select(e => new { e.BeforeJson, e.AfterJson })
            .ToListAsync(ct);
        keys.UnionWith(entries.SelectMany(
            e => ChangeJournalValueWriter.BlobShas(e.BeforeJson).Concat(ChangeJournalValueWriter.BlobShas(e.AfterJson))));
    }

    private async Task AddSameBytesAsync(HashSet<string> keys, IQueryable<byte[]?> photo)
    {
        if (await photo.FirstOrDefaultAsync(ct) is { Length: > 0 } bytes)
        {
            var length = bytes.LongLength;
            keys.UnionWith(await db.JournalBlobs.Where(b => b.Len == length && b.Bytes == bytes).Select(b => b.Sha256).ToListAsync(ct));
        }
    }
}
