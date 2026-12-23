// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// What starting again may delete: only what the first scan brought, by the ids its update recorded, without the holds a
/// person added. Everything else that would be lost stops it, so something a later version of the app puts on a wall is never taken for the scan's.
/// </summary>
public sealed partial class WallScanProcessService
{
    /// <summary>What the wall's first scan brought; null when no scan made this wall, or it was updated or got another model since.</summary>
    private static async Task<FirstScanContent?> FirstScanAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var generation = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => (int?)w.CurrentGeneration).FirstOrDefaultAsync(ct);
        var model = await db.WallGeometryModels.AsNoTracking().Where(m => m.WallId == wallId && m.IsActive)
            .Select(m => new { m.Id, m.Source }).FirstOrDefaultAsync(ct);
        if (generation is not (0 or 1) || model is null)
        {
            return null;
        }

        var jobs = await db.GpuJobs.AsNoTracking().Where(j => j.WallId == wallId && j.Kind == GpuJobKind.ProcessScan)
            .Select(j => new { j.Id, j.CaptureId }).ToListAsync(ct);
        if (jobs.FirstOrDefault(j => ScanResultImporter.ProposalSource(j.Id) == model.Source) is not { } job)
        {
            return null;
        }

        if (generation == 0)
        {
            // Its model was confirmed, but its photos and holds never came onto the wall.
            return new FirstScanContent(job.CaptureId, job.Id, model.Id, true, [], []);
        }

        var session = await db.WallUpdateSessions.Where(
                s => s.WallId == wallId && s.StagedGeneration == 1 && s.Status == WallUpdateSessionStatus.Promoted && s.ScanModelId == model.Id)
            .Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        if (session is null)
        {
            return null;
        }

        var after = await db.WallUpdateRecords
            .Where(r => r.WallId == wallId && r.SessionId == session && r.ToGeneration == 1 && r.UndoneAt == null)
            .Select(r => r.AfterJson).FirstOrDefaultAsync(ct);
        var brought = after is null ? null : WallState.FromJson(after);
        return new FirstScanContent(
            job.CaptureId, job.Id, model.Id, brought is not null, brought?.Panels ?? [], brought is null ? [] : [.. brought.Prints.Keys]);
    }

    /// <summary>Why the wall cannot start again now; null when everything that would be deleted came from the scan and nothing is under way.</summary>
    private static async Task<string?> StartAgainStopAsync(BlocwerkDbContext db, Guid wallId, FirstScanContent first, CancellationToken ct)
    {
        if (await db.Boulders.IgnoreQueryFilters().AnyAsync(b => b.WallId == wallId, ct))
        {
            return StartAgainStops.Boulder;
        }

        if (await UnderWayAsync(db, wallId, ct) is { } underWay)
        {
            return underWay;
        }

        if (!first.Recorded)
        {
            return StartAgainStops.NotRecorded;
        }

        var photos = await db.WallPanels.IgnoreQueryFilters().CountAsync(p => p.WallId == wallId && !first.Panels.Contains(p.Id), ct);
        if (photos > 0)
        {
            return StartAgainStops.PhotosAdded(photos);
        }

        if (await PhotoChangedAsync(db, wallId, first, ct))
        {
            return StartAgainStops.PhotoChanged;
        }

        // The record also has what a person added in the update's own check, before it was applied. Those are not detected,
        // and no later edit of a detected hold changes that mark.
        var holds = await db.Holds.IgnoreQueryFilters().CountAsync(h => h.WallId == wallId && (!first.Holds.Contains(h.Id) || !h.IsAutoDetected), ct);
        return holds > 0 ? StartAgainStops.HoldsAdded(holds) : null;
    }

    /// <summary>The same work an undo of an update waits for, and a scan being processed.</summary>
    private static async Task<string?> UnderWayAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        if (await HasOpenUpdateAsync(db, wallId, ct)
            || await db.WallCaptures.AnyAsync(
                c => c.WallId == wallId && c.GeometryMode == WallCaptureGeometryMode.Device
                    && c.Status >= WallCaptureStatus.ProcessingQueued && c.Status <= WallCaptureStatus.Importing, ct))
        {
            return StartAgainStops.OpenUpdate;
        }

        if (await db.WallPanels.AnyAsync(p => p.WallId == wallId && p.StagedPhoto != null, ct))
        {
            return StartAgainStops.UnconfirmedPhoto;
        }

        return await WallUndoGuard.CaptureAtWorkAsync(db, wallId, ct) ? StartAgainStops.Capture : null;
    }

    /// <summary>
    /// A photo put in place of one of the scan's keeps the panel's id but raises its revision. A crop does too, but it is
    /// still the scan's photo, with the original kept beside it.
    /// </summary>
    private static async Task<bool> PhotoChangedAsync(BlocwerkDbContext db, Guid wallId, FirstScanContent first, CancellationToken ct) =>
        await db.WallPanels.AnyAsync(p => p.WallId == wallId && p.PhotoRevision > 0 && !db.WallPanelCrops.Any(c => c.WallPanelId == p.Id), ct)
        || await db.ActivityLog.IgnoreQueryFilters().AnyAsync(a => a.WallId == wallId && a.Type == ActivityType.WallPhotoUploaded, ct)
        || (first.Panels.Count == 0 && await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == wallId && w.Photo != null, ct));
}
