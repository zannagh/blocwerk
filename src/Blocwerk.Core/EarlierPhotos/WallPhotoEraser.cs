// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>
/// Puts grey pictures in the place of one wall's copies of some photos, inside the caller's transaction. Every write goes
/// past the change history on purpose (<c>ExecuteUpdate</c>): a tracked save would store the old photo there once more.
/// </summary>
internal sealed partial class WallPhotoEraser(
    BlocwerkDbContext db, Guid wallId, WallPhotoRows rows, IReadOnlySet<string> shas, HistoryOfOtherWalls others, CancellationToken ct)
{
    private readonly Dictionary<string, byte[]> greys = new(StringComparer.Ordinal);
    private readonly DateTimeOffset now = DateTimeOffset.UtcNow;

    /// <summary>Gets the hashes of all removed bytes: the ones asked for, and older cuts found in the change history.</summary>
    public HashSet<string> Removed { get; } = new(shas, StringComparer.Ordinal);

    /// <summary>Gets the stored names of the files whose rows went.</summary>
    public List<string> Files { get; } = [];

    /// <summary>Blanks the rows and the change history's copies, and drops the close-ups and the uploaded original.</summary>
    /// <param name="keep">Hashes of photos that stay, whatever the history says.</param>
    /// <returns>A task.</returns>
    public async Task RunAsync(IReadOnlySet<string> keep)
    {
        // The history first: its copies are also looked up by the bytes the rows still hold.
        var history = new WallPhotoHistory(db, rows, shas, ct);
        foreach (var key in await history.KeysAsync())
        {
            await BlankHistoryCopyAsync(key, keep);
        }

        await BlankPanelsAsync();
        await BlankOriginalsAsync();
        await BlankResetsAsync();
        await BlankWallAsync();
        await DropCloseUpsAsync();
        await DropUploadsAsync();
    }

    /// <summary>The history's key stays, as when metadata is removed, so its entries still find a picture.</summary>
    private async Task BlankHistoryCopyAsync(string key, IReadOnlySet<string> keep)
    {
        var row = db.JournalBlobs.Where(b => b.Sha256 == key);
        if (await row.Select(b => b.Bytes).FirstOrDefaultAsync(ct) is not { Length: > 0 } bytes)
        {
            return;
        }

        var sha = ContentHash.ToHex(ContentHash.Of(bytes))!;
        if (keep.Contains(sha))
        {
            return;
        }

        Removed.Add(sha);
        if (await others.NeedAsync(key, bytes))
        {
            return;
        }

        var grey = Grey(sha, bytes);
        await row.ExecuteUpdateAsync(s => s.SetProperty(b => b.Bytes, grey).SetProperty(b => b.Len, grey.LongLength), ct);
    }

    private async Task BlankPanelsAsync()
    {
        foreach (var panel in rows.Panels.Where(p => shas.Contains(p.Sha)))
        {
            var row = db.WallPanels.IgnoreQueryFilters().Where(p => p.Id == panel.Id);
            var grey = await GreyAsync(panel.Sha, row.AsNoTracking().Select(p => p.Photo));
            var hash = ContentHash.Of(grey);
            await row.ExecuteUpdateAsync(
                s => s.SetProperty(p => p.Photo, grey).SetProperty(p => p.PhotoSha256, hash)
                    .SetProperty(p => p.PhotoContentType, GreyPhoto.ContentType)
                    .SetProperty(p => p.PhotoRevision, p => p.PhotoRevision + 1)
                    .SetProperty(p => p.PhotoRemovedAt, now),
                ct);
        }
    }

    private async Task BlankOriginalsAsync()
    {
        foreach (var panel in rows.Panels.Where(p => p.OriginalSha is not null && shas.Contains(p.OriginalSha)))
        {
            var row = db.WallPanelCrops.IgnoreQueryFilters().Where(c => c.WallPanelId == panel.Id);
            var grey = await GreyAsync(panel.OriginalSha!, row.AsNoTracking().Select(c => (byte[]?)c.OriginalPhoto));
            var hash = ContentHash.Of(grey);
            await row.ExecuteUpdateAsync(
                s => s.SetProperty(c => c.OriginalPhoto, grey).SetProperty(c => c.OriginalPhotoSha256, hash)
                    .SetProperty(c => c.OriginalPhotoContentType, GreyPhoto.ContentType),
                ct);
        }
    }

    private async Task BlankResetsAsync()
    {
        foreach (var reset in rows.Resets.Where(r => shas.Contains(r.Sha)))
        {
            var row = db.WallResets.IgnoreQueryFilters().Where(r => r.Id == reset.Id);
            var grey = await GreyAsync(reset.Sha, row.AsNoTracking().Select(r => r.PreviousPhoto));
            var hash = ContentHash.Of(grey);
            await row.ExecuteUpdateAsync(
                s => s.SetProperty(r => r.PreviousPhoto, grey).SetProperty(r => r.PreviousPhotoSha256, hash)
                    .SetProperty(r => r.PreviousPhotoContentType, GreyPhoto.ContentType)
                    .SetProperty(r => r.PhotoRemovedAt, now),
                ct);
        }
    }

    /// <summary>The wall row's own copy, when it still holds the photo behind a newer middle panel, or on a demo copy.</summary>
    private async Task BlankWallAsync()
    {
        if (rows.WallSha is not { } wallSha || !shas.Contains(wallSha))
        {
            return;
        }

        var row = db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId);
        var grey = await GreyAsync(wallSha, row.AsNoTracking().Select(w => w.Photo));
        var hash = ContentHash.Of(grey);
        await row.ExecuteUpdateAsync(
            s => s.SetProperty(w => w.Photo, grey).SetProperty(w => w.PhotoSha256, hash)
                .SetProperty(w => w.PhotoContentType, GreyPhoto.ContentType),
            ct);
    }

    /// <summary>The close-up tiles cut for these photos. Which files other rows share (a demo copy's) is the caller's to check.</summary>
    private async Task DropCloseUpsAsync()
    {
        var hashes = Removed.Select(s => ContentHash.FromHex(s)!).ToList();
        var zooms = await db.WallScanZooms.IgnoreQueryFilters()
            .Where(z => z.Panel.WallId == wallId && hashes.Contains(z.PhotoSha256)).Select(z => z.Id).ToListAsync(ct);
        var files = db.WallScanFiles.IgnoreQueryFilters().Where(f => f.ZoomId != null && zooms.Contains(f.ZoomId.Value));
        Files.AddRange(await files.Select(f => f.StoredPath).ToListAsync(ct));
        await files.ExecuteDeleteAsync(ct);
        await db.WallScanZooms.IgnoreQueryFilters().Where(z => zooms.Contains(z.Id)).ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// The upload the panel photo was taken from: the very same bytes among a capture's photos, which otherwise stay for a
    /// month, or for good behind the 3D model shown. The capture's other photos stay.
    /// </summary>
    private async Task DropUploadsAsync()
    {
        var hashes = Removed.ToList();
        var uploads = await db.WallCapturePhotos.IgnoreQueryFilters()
            .Where(p => p.Capture.WallId == wallId && hashes.Contains(p.ContentHash))
            .Select(p => new { p.Id, p.StoredPath }).ToListAsync(ct);
        var ids = uploads.ConvertAll(p => p.Id);
        Files.AddRange(uploads.Select(p => p.StoredPath));
        await db.WallCapturePhotos.IgnoreQueryFilters().Where(p => ids.Contains(p.Id)).ExecuteDeleteAsync(ct);
    }

    private async Task<byte[]> GreyAsync(string sha, IQueryable<byte[]?> photo) =>
        greys.TryGetValue(sha, out var known) ? known : Grey(sha, await photo.FirstAsync(ct) ?? []);

    private byte[] Grey(string sha, byte[] photo) =>
        greys.TryGetValue(sha, out var known) ? known : greys[sha] = GreyPhoto.Like(photo);
}
