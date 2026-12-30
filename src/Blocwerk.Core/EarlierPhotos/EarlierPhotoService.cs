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
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Walls;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary><see cref="IEarlierPhotoService"/>. The database first, in one transaction; then the files.</summary>
public sealed partial class EarlierPhotoService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    ICaptureFileStore files,
    RemovedPhotoFiles scaledCopies,
    GalleryCopies gallery,
    ILogger<EarlierPhotoService> logger,
    IKioskContext? kioskContext = null,
    TrainingFileStore? trainingFiles = null) : IEarlierPhotoService, IEarlierPhotoAdministration
{
    /// <summary>The refusal for a photo the wall shows now.</summary>
    public const string TodaysMessage = "The wall shows this photo today, so it cannot be removed. Update the wall with a new photo first.";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<EarlierPhoto>> ListAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(wallId, ct);
        return await ListAsync(db, wallId, ct);
    }

    /// <inheritdoc/>
    public async Task<EarlierPhotoRemoval> RemoveAsync(Guid wallId, EarlierPhotoKind kind, Guid id, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(wallId, ct);
        return await RemoveAsync(db, wallId, kind, id, ct);
    }

    private static async Task<List<EarlierPhoto>> ListAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var rows = await WallPhotoRows.LoadAsync(db, wallId, ct);
        bool Todays(string sha, DateTimeOffset? removedAt) => removedAt is null && rows.SamePicture(sha).Overlaps(rows.Todays);
        var facts = await EarlierPhotoFacts.LoadAsync(db, wallId, rows, ct);
        var onPanels = rows.Panels.Select(p => p.Sha).ToHashSet(StringComparer.Ordinal);
        var panels = rows.Panels.Where(p => !rows.LiveIds.Contains(p.Id)).Select(p => facts.Complete(
            new EarlierPhoto(EarlierPhotoKind.Panel, p.Id, PanelPositionName.Describe(p.Col, p.Row), p.Generation, p.At, p.Sha, p.RemovedAt, Todays(p.Sha, p.RemovedAt)),
            facts.ReplacedBy(p)));
        var resets = rows.Resets.Where(r => !onPanels.Contains(r.Sha)).Select(r => facts.Complete(
            new EarlierPhoto(EarlierPhotoKind.Reset, r.Id, PanelPositionName.Describe(0, 0), r.Generation, r.At, r.Sha, r.RemovedAt, Todays(r.Sha, r.RemovedAt)),
            r.Generation + 1));
        return panels.Concat(resets)
            .OrderByDescending(p => p.ReplacedBy).ThenBy(p => p.Position, StringComparer.Ordinal).ThenBy(p => p.Id)
            .ToList();
    }

    private async Task<EarlierPhotoRemoval> RemoveAsync(BlocwerkDbContext db, Guid wallId, EarlierPhotoKind kind, Guid id, CancellationToken ct)
    {
        using var holdWrite = await WallHoldWriteLock.AcquireAsync(wallId, ct: ct);
        List<Guid> walls;
        List<string> unused;
        List<string?> trained;
        List<(Guid Id, string Name)> uploads;
        var scans = new ScanOriginals(db, files, wallId, ct);
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await WallVersionLock.TakeAsync(db, wallId, ct);
            await WallUndoGuard.EnsureQuietAsync(db, wallId, ct);
            var rows = await WallPhotoRows.LoadAsync(db, wallId, ct);
            if (Find(rows, kind, id) is not { } sha)
            {
                return new EarlierPhotoRemoval(ScanOriginalStays: null);
            }

            var shas = rows.SamePicture(sha);
            if (shas.Overlaps(rows.Todays))
            {
                throw new UserFacingException(TodaysMessage);
            }

            await scans.FindAsync(rows.Panels.Where(p => shas.Contains(p.Sha)));
            (walls, var dropped, var removed) = await EraseAsync(db, wallId, rows, shas, ct);
            uploads = await gallery.DropAsync(db, wallId, shas, ct);
            var panels = rows.Panels.Where(p => shas.Contains(p.Sha)).Select(p => p.Id).ToList();
            trained = await TrainingWallConsents.TakeBackPanelsAsync(db, wallId, panels, DateTimeOffset.UtcNow, ct);
            db.ActivityLog.Add(new ActivityLogEntry { WallId = wallId, UserId = db.CurrentUserId, Type = ActivityType.WallPhotoRemoved });
            await db.SaveChangesAsync(ct);
            unused = [.. await UnusedAsync(db, dropped, ct), .. await scans.DropResultsAsync(removed)];
            await transaction.CommitAsync(CancellationToken.None);
        }

        logger.LogInformation("Earlier photo {Kind} {Id} of wall {WallId} removed by {UserId}", kind, id, wallId, db.CurrentUserId);
        trainingFiles?.TryDelete(trained);
        await DeleteFilesAsync(walls, unused, uploads, scans);
        return new EarlierPhotoRemoval(scans.Unclear);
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
    private async Task<(List<Guid> Walls, List<string> Files, HashSet<string> Removed)> EraseAsync(
        BlocwerkDbContext db, Guid wallId, WallPhotoRows rows, HashSet<string> shas, CancellationToken ct)
    {
        var demos = await db.Walls.IgnoreQueryFilters().Where(w => w.IsDemo && w.DemoSourceWallId == wallId).Select(w => w.Id).ToListAsync(ct);

        var others = new HistoryOfOtherWalls(db, [wallId, .. demos], ct);

        // Read before the rows are grey. The demo's copy was cleaned on the way, so a photo with metadata has another hash there.
        var inDemo = demos.Count == 0 ? shas : await WithCleanedAsync(db, rows, shas, ct);
        var own = new WallPhotoEraser(db, wallId, rows, shas, others, ct);
        await own.RunAsync(rows.Staying(shas));
        await own.RecordAsync(logger);
        var dropped = own.Files.ToList();
        foreach (var demo in demos)
        {
            await WallVersionLock.TakeAsync(db, demo, ct);
            var demoRows = await WallPhotoRows.LoadAsync(db, demo, ct);
            var copy = new WallPhotoEraser(db, demo, demoRows, inDemo, others, ct);
            await copy.RunAsync(rows.Staying(inDemo).Union(demoRows.Staying(inDemo)).ToHashSet(StringComparer.Ordinal));
            await copy.RecordAsync(logger);
            dropped.AddRange(copy.Files);
        }

        return ([wallId, .. demos], dropped, own.Removed);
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

    private static async Task<List<string>> UnusedAsync(BlocwerkDbContext db, List<string> dropped, CancellationToken ct)
    {
        var uploads = await db.WallCapturePhotos.IgnoreQueryFilters()
            .Where(p => dropped.Contains(p.StoredPath)).Select(p => p.StoredPath).ToListAsync(ct);
        return (await SharedCaptureFiles.UnreferencedScanFilesAsync(db, dropped, ct)).Except(uploads, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// The photo is gone from the database by now, so a file that cannot be deleted is not the person's to solve, and never
    /// keeps the next one. The sweep tries the captures' files and the scaled copies again; a gallery file only the log names,
    /// and a scan's upload goes with the scan's other files.
    /// </summary>
    private async Task DeleteFilesAsync(List<Guid> walls, List<string> unused, List<(Guid Id, string Name)> uploads, ScanOriginals scans)
    {
        List<(string What, Func<Task> Delete)> steps =
        [
            .. scans.Steps().Select(s => (s.What, Step(s.Delete))),
            .. unused.Select(name => ($"capture file {name}", Step(() => files.Delete(name)))),
            .. uploads.Select(u => ($"gallery file {u.Name}", Step(() => gallery.DeleteFile(u.Name)))),
            .. uploads.Select(u => ($"scaled copies of upload {u.Id}", Step(() => scaledCopies.DeleteOfUpload(u.Id)))),
            .. walls.Select(wall => ($"scaled copies of wall {wall}", (Func<Task>)(() => scaledCopies.DeleteAsync(wall, CancellationToken.None)))),
        ];
        foreach (var (what, delete) in steps)
        {
            try
            {
                await delete();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "A removed photo of wall {WallId} is still on disk: {What} could not be deleted", walls[0], what);
            }
        }
    }

    private static Func<Task> Step(Action delete) => () =>
    {
        delete();
        return Task.CompletedTask;
    };

    private Task<BlocwerkDbContext> OpenAsync(Guid wallId, CancellationToken ct) =>
        OpenAsync((db, userId) => WallAdminGuard.EnsureWallAdminAsync(db, wallId, userId, ct), ct);

    private async Task<BlocwerkDbContext> OpenAsync(Func<BlocwerkDbContext, Guid, Task> ensureAllowed, CancellationToken ct)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        var db = await dbContextFactory.CreateDbContextAsync(ct);
        try
        {
            db.CurrentUserId = user.Id;
            KioskGuard.EnsureNotKiosk(kioskContext, db, "Removing an earlier wall photo");
            await ensureAllowed(db, user.Id);
            return db;
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
