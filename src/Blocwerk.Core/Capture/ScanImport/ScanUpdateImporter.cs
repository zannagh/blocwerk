// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.ScanImport.Viewer;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// EXPERIMENTAL. Takes the photos of a processed 3D scan as an UPDATE of the wall itself (unlike
/// <see cref="ScanPipelineImporter"/>, which copies the wall): they are staged as the next generation and the normal
/// confirm screen opens on them. Nothing goes live before a person applies it. Every wall takes scans. The scan's
/// cleaned point cloud, when the pipeline wrote one, is kept with the scan first (<see cref="ScanPointCloud"/>). When the
/// pipeline wrote a <c>viewer/</c> folder, its zoom tiles, cameras and mesh are staged with the update
/// (<see cref="ScanViewerImporter"/>).
/// </summary>
public sealed class ScanUpdateImporter(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    WallRefreshQueue queue,
    ScanViewerImporter viewerImporter,
    ScanPointCloud pointCloud)
{
    /// <summary>
    /// Stages the scan in <paramref name="root"/> on the wall and opens its update run; returns the run's id.
    /// <paramref name="heldScanLock"/>: the scan whose <c>CaptureImportLocks</c> lock the caller already holds (a scan job's
    /// import holds it for the whole import), so storing that scan's cloud does not take it a second time.
    /// </summary>
    public async Task<Guid> ImportAsync(
        Guid wallId,
        string root,
        IReadOnlyDictionary<string, (int Col, int Row)> photos,
        IWallBigUpdateService bigUpdate,
        Guid userId,
        CancellationToken ct,
        Guid? heldScanLock = null)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        db.CurrentUserId = userId;
        if (!await db.Walls.AnyAsync(w => w.Id == wallId, ct))
        {
            throw new UserFacingException("Wall not found");
        }

        var model = await db.WallGeometryModels.AsNoTracking().FirstOrDefaultAsync(m => m.WallId == wallId && m.IsActive, ct)
            ?? throw new UserFacingException("The wall has no 3D model, so a scan cannot be compared with it.");
        if (await db.WallRefreshes.AnyAsync(r => r.WallId == wallId && r.Status <= WallRefreshStatus.Applying, ct))
        {
            throw new UserFacingException("Another update of this wall is open. Finish or discard it first.");
        }

        var panels = LoadPanels(root, model, photos);

        // Read and checked whole before anything is stored, so a broken viewer folder or cloud stages nothing.
        var viewer = ScanViewerFolder.Load(root);
        if (viewer is not null)
        {
            ScanViewerPhotoCheck.EnsureMatches(viewer, panels);
        }

        // The cloud is the scan's own, whatever becomes of the update.
        if (await pointCloud.CheckAsync(root, wallId, ct) is { } cloud)
        {
            await pointCloud.StoreAsync(cloud, ct, heldScanLock);
        }

        await bigUpdate.StageScanAsync(wallId, panels, model.Id);
        if (viewer is not null)
        {
            await viewerImporter.StageAsync(viewer, wallId, bigUpdate, ct);
        }

        return await OpenRunAsync(db, wallId, userId, ct);
    }

    private static List<BigUpdatePhoto> LoadPanels(string root, WallGeometryModel model, IReadOnlyDictionary<string, (int Col, int Row)> photos)
    {
        var doc = WallGeometryDocument.Parse(model.Json) ?? throw new UserFacingException("The wall's 3D model cannot be read.");
        return ScanPhotoPanels.Load(new ScanPipelineFolder(root), doc, photos);
    }

    private async Task<Guid> OpenRunAsync(BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken ct)
    {
        var session = await WallUpdateSessions.FindOpenAsync(db, wallId, ct) ?? throw new UserFacingException("The scan was not staged.");
        var run = new WallRefresh
        {
            WallId = wallId,
            CreatedByUserId = userId,
            Status = WallRefreshStatus.Running,
            UpdateSessionId = session.Id,
            StepsJson = RefreshTimeline.Write(RefreshTimeline.Initial()),
        };
        db.WallRefreshes.Add(run);
        await db.SaveChangesAsync(ct);
        queue.Enqueue(run.Id, userId);
        return run.Id;
    }
}
