// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Data;
using Blocwerk.Core.Demo;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary><see cref="IEarlierPhotoService"/>. The database first, in one transaction; then the files.</summary>
public sealed class EarlierPhotoService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    ICaptureFileStore files,
    RemovedPhotoFiles scaledCopies,
    ILogger<EarlierPhotoService> logger,
    IKioskContext? kioskContext = null) : IEarlierPhotoService
{
    /// <summary>The refusal for a photo the wall shows now.</summary>
    public const string TodaysMessage = "The wall shows this photo today, so it cannot be removed. Update the wall with a new photo first.";

    private const string FeedSite = "earlier-photo-removed";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<EarlierPhoto>> ListAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(wallId, ct);
        var rows = await WallPhotoRows.LoadAsync(db, wallId, ct);
        bool Todays(string sha, DateTimeOffset? removedAt) => removedAt is null && rows.SamePicture(sha).Overlaps(rows.Todays);
        var onPanels = rows.Panels.Select(p => p.Sha).ToHashSet(StringComparer.Ordinal);
        var panels = rows.Panels.Where(p => !rows.LiveIds.Contains(p.Id)).Select(p => new EarlierPhoto(
            EarlierPhotoKind.Panel, p.Id, PanelPositionName.Describe(p.Col, p.Row), p.Generation, p.At, p.Sha, p.RemovedAt, Todays(p.Sha, p.RemovedAt)));
        var resets = rows.Resets.Where(r => !onPanels.Contains(r.Sha)).Select(r => new EarlierPhoto(
            EarlierPhotoKind.Reset, r.Id, PanelPositionName.Describe(0, 0), r.Generation, r.At, r.Sha, r.RemovedAt, Todays(r.Sha, r.RemovedAt)));
        return panels.Concat(resets)
            .OrderByDescending(p => p.Generation).ThenBy(p => p.Position, StringComparer.Ordinal).ThenBy(p => p.Id)
            .ToList();
    }

    /// <inheritdoc/>
    public async Task RemoveAsync(Guid wallId, EarlierPhotoKind kind, Guid id, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(wallId, ct);
        using var holdWrite = await WallHoldWriteLock.AcquireAsync(wallId, ct: ct);
        List<Guid> walls;
        List<string> unused;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await WallVersionLock.TakeAsync(db, wallId, ct);
            await WallUndoGuard.EnsureQuietAsync(db, wallId, ct);
            var rows = await WallPhotoRows.LoadAsync(db, wallId, ct);
            if (Find(rows, kind, id) is not { } sha)
            {
                return;
            }

            var shas = rows.SamePicture(sha);
            if (shas.Overlaps(rows.Todays))
            {
                throw new UserFacingException(TodaysMessage);
            }

            (walls, var dropped) = await EraseAsync(db, wallId, rows, shas, ct);
            db.ActivityLog.Add(new ActivityLogEntry { WallId = wallId, UserId = db.CurrentUserId, Type = ActivityType.WallPhotoRemoved });
            await db.SaveChangesAsync(ct);
            unused = await UnusedAsync(db, dropped, ct);
            await transaction.CommitAsync(CancellationToken.None);
        }

        logger.LogInformation("Earlier photo {Kind} {Id} of wall {WallId} removed by {UserId}", kind, id, wallId, db.CurrentUserId);
        await DeleteFilesAsync(walls, unused);
    }

    /// <summary>The photo's hash, or null when it is removed already.</summary>
    private static string? Find(WallPhotoRows rows, EarlierPhotoKind kind, Guid id)
    {
        var (sha, removedAt) = kind == EarlierPhotoKind.Panel
            ? rows.Panels.Where(p => p.Id == id).Select(p => (p.Sha, p.RemovedAt)).FirstOrDefault()
            : rows.Resets.Where(r => r.Id == id).Select(r => (r.Sha, r.RemovedAt)).FirstOrDefault();
        if (sha is null)
        {
            throw new UserFacingException("This photo is not there any more.");
        }

        return removedAt is null ? sha : null;
    }

    /// <summary>The wall itself, then its demo copy, which may show the photo as its own.</summary>
    private async Task<(List<Guid> Walls, List<string> Files)> EraseAsync(
        BlocwerkDbContext db, Guid wallId, WallPhotoRows rows, HashSet<string> shas, CancellationToken ct)
    {
        var demos = await db.Walls.IgnoreQueryFilters().Where(w => w.IsDemo && w.DemoSourceWallId == wallId).Select(w => w.Id).ToListAsync(ct);

        // Read before the rows are grey. The demo's copy was cleaned on the way, so a photo with metadata has another hash there.
        var inDemo = demos.Count == 0 ? shas : await WithCleanedAsync(db, rows, shas, ct);
        var own = new WallPhotoEraser(db, wallId, rows, shas, ct);
        await own.RunAsync(rows.Todays);
        await RecordAsync(db, wallId, own.Removed, ct);
        var dropped = own.Files.ToList();
        foreach (var demo in demos)
        {
            await WallVersionLock.TakeAsync(db, demo, ct);
            var copy = new WallPhotoEraser(db, demo, await WallPhotoRows.LoadAsync(db, demo, ct), inDemo, ct);
            await copy.RunAsync(rows.Todays);
            await RecordAsync(db, demo, copy.Removed, ct);
            dropped.AddRange(copy.Files);
        }

        return ([wallId, .. demos], dropped);
    }

    private static async Task<HashSet<string>> WithCleanedAsync(
        BlocwerkDbContext db, WallPhotoRows rows, HashSet<string> shas, CancellationToken ct)
    {
        var all = new HashSet<string>(shas, StringComparer.Ordinal);
        foreach (var id in rows.Panels.Where(p => shas.Contains(p.Sha)).Select(p => p.Id))
        {
            var photo = await db.WallPanels.IgnoreQueryFilters().AsNoTracking().Where(p => p.Id == id).Select(p => p.Photo).FirstAsync(ct);
            if (ContentHash.ToHex(ContentHash.Of(DemoPhotos.Clean(photo))) is { } cleaned)
            {
                all.Add(cleaned);
            }
        }

        return all;
    }

    /// <summary>Keeps the hashes, and tells everybody who has the wall open that its photos changed.</summary>
    private async Task RecordAsync(BlocwerkDbContext db, Guid wallId, HashSet<string> removed, CancellationToken ct)
    {
        var known = (await db.WallRemovedPhotos.IgnoreQueryFilters().Where(p => p.WallId == wallId).Select(p => p.PhotoSha256).ToListAsync(ct))
            .Select(h => ContentHash.ToHex(h)!).ToHashSet(StringComparer.Ordinal);
        db.WallRemovedPhotos.AddRange(removed.Where(s => !known.Contains(s)).Select(s => new WallRemovedPhoto
        {
            WallId = wallId,
            PhotoSha256 = ContentHash.FromHex(s)!,
            RemovedByUserId = db.CurrentUserId,
        }));
        var generation = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.CurrentGeneration).FirstAsync(ct);
        await FeedBulkWrite.AppendAsync(
            db,
            FeedSite,
            [FeedBulkRows.Manifest(wallId, FeedAudience.Wall, actor: null), FeedBulkRows.WallUpdated(wallId, generation, FeedAudience.Wall, actor: null)],
            logger);
    }

    private static async Task<List<string>> UnusedAsync(BlocwerkDbContext db, List<string> dropped, CancellationToken ct)
    {
        var uploads = await db.WallCapturePhotos.IgnoreQueryFilters()
            .Where(p => dropped.Contains(p.StoredPath)).Select(p => p.StoredPath).ToListAsync(ct);
        return (await SharedCaptureFiles.UnreferencedScanFilesAsync(db, dropped, ct)).Except(uploads, StringComparer.Ordinal).ToList();
    }

    /// <summary>The photo is gone from the database by now: what fails here is tried again by the sweep, not by the person.</summary>
    private async Task DeleteFilesAsync(List<Guid> walls, List<string> unused)
    {
        try
        {
            unused.ForEach(files.Delete);
            foreach (var wall in walls)
            {
                await scaledCopies.DeleteAsync(wall, CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Not every file of a removed photo of wall {WallId} could be deleted; the sweep tries again", walls[0]);
        }
    }

    private async Task<BlocwerkDbContext> OpenAsync(Guid wallId, CancellationToken ct)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        var db = await dbContextFactory.CreateDbContextAsync(ct);
        try
        {
            db.CurrentUserId = user.Id;
            KioskGuard.EnsureNotKiosk(kioskContext, db, "Removing an earlier wall photo");
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, ct);
            return db;
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
