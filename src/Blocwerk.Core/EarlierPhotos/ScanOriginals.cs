// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>
/// The photo as the phone sent it with a scan. Its bytes are not the wall photo's, so it is found by the scan's own records:
/// the applied update of the panel's version, the scan job that opened it, and the upload that job put on the panel's place.
/// The panel's close-up says that it still showed that photo. Where one of them is missing, nothing is deleted.
/// </summary>
internal sealed class ScanOriginals(BlocwerkDbContext db, ICaptureFileStore files, Guid wallId, CancellationToken ct)
{
    private readonly ScanStorage storage = new(files);
    private readonly ScanJobFiles jobFiles = new(files);
    private readonly List<Upload> found = [];

    /// <summary>Gets a value indicating whether a photo came with a scan whose records do not name its upload.</summary>
    public bool Unclear { get; private set; }

    /// <summary>Looks the uploads up, while the close-ups are still there.</summary>
    /// <param name="panels">The panels whose photo goes.</param>
    /// <returns>A task.</returns>
    public async Task FindAsync(IEnumerable<WallPhotoRows.PanelRow> panels)
    {
        if (!storage.HasFolder)
        {
            return;
        }

        foreach (var panel in panels)
        {
            var updates = await db.WallUpdateSessions.IgnoreQueryFilters()
                .Where(s => s.WallId == wallId && s.StagedGeneration == panel.Generation && s.ScanModelId != null
                    && s.Status == WallUpdateSessionStatus.Promoted)
                .Select(s => (Guid?)s.Id).ToListAsync(ct);
            if (updates.Count > 0)
            {
                await FindAsync(panel, updates);
            }
        }
    }

    /// <summary>
    /// Forgets the kept results of the scans whose photo went: each holds the picture once more, and is only there to import
    /// the scan again, which is refused once its update was applied. The lens, the 3D view and the reports have copies of their own.
    /// </summary>
    /// <param name="removed">The hashes of the photos that went.</param>
    /// <returns>The stored names of the results.</returns>
    public async Task<List<string>> DropResultsAsync(IReadOnlySet<string> removed)
    {
        var dropped = new List<string>();
        foreach (var upload in found.ToList())
        {
            var jobs = db.GpuJobs.IgnoreQueryFilters().Where(j => j.CaptureId == upload.ScanId && j.Kind == GpuJobKind.ProcessScan);
            if (!upload.Shown.Overlaps(removed) || !await IsDoneAsync(upload.ScanId, jobs))
            {
                Unclear |= (await jobs.AsNoTracking().ToListAsync(ct)).Exists(StillHasFiles);
                found.Remove(upload);
                continue;
            }

            dropped.AddRange(await jobs.Where(j => j.ResultPath != null).Select(j => j.ResultPath!).ToListAsync(ct));
            await jobs.Where(j => j.ResultPath != null).ExecuteUpdateAsync(
                s => s.SetProperty(j => j.ResultPath, (string?)null).SetProperty(j => j.LeftoverDroppedAt, DateTimeOffset.UtcNow), ct);
        }

        return dropped.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Deletes the uploads, once the photo is gone from the database for sure; one step for each.</summary>
    /// <returns>What each step deletes, and the step.</returns>
    public IEnumerable<(string What, Action Delete)> Steps() => found.Distinct().Select<Upload, (string What, Action Delete)>(
        u => ($"an uploaded photo of scan {u.ScanId}", () =>
        {
            ScanRawFiles.DeletePhoto(storage, u.ScanId, u.Name);
            jobFiles.DropLeftoverResults(u.ScanId);
        }));

    private async Task FindAsync(WallPhotoRows.PanelRow panel, List<Guid?> updates)
    {
        var runs = await db.WallRefreshes.IgnoreQueryFilters().Where(r => updates.Contains(r.UpdateSessionId)).Select(r => (Guid?)r.Id).ToListAsync(ct);
        var jobs = await db.GpuJobs.IgnoreQueryFilters().AsNoTracking()
            .Where(j => j.WallId == wallId && j.Kind == GpuJobKind.ProcessScan && j.InstalledAt != null).ToListAsync(ct);
        var shown = await db.WallScanZooms.IgnoreQueryFilters().Where(z => z.PanelId == panel.Id).Select(z => z.PhotoSha256).ToListAsync(ct);
        var own = jobs.Where(j => jobFiles.RecordedRun(j.CaptureId, j.Id) is { } run && runs.Contains(run)).ToList();
        if (own is [var job] && UploadOf(job, panel) is { } name)
        {
            found.Add(new Upload(job.CaptureId, name, shown.Select(h => ContentHash.ToHex(h)!).ToHashSet(StringComparer.Ordinal)));
        }
        else
        {
            Unclear |= jobs.Exists(StillHasFiles);
        }
    }

    /// <summary>False once retention took the scan's uploads and its result: then no copy is left to speak of.</summary>
    private bool StillHasFiles(GpuJob job) =>
        job.ResultPath is not null || (Directory.Exists(storage.Folder(job.CaptureId)) && ScanRawFiles.RemovedAt(storage, job.CaptureId) is null);

    private string? UploadOf(GpuJob job, WallPhotoRows.PanelRow panel)
    {
        try
        {
            var names = jobFiles.Read(job).Photos.Where(p => p.Col == panel.Col && p.Row == panel.Row).Select(p => p.Uploaded).ToList();
            return names is [var name] && ScanFileNames.KindOf(name) == ScanFileKind.Photo ? name : null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The scan is on the wall, and nothing processes or imports it now.</summary>
    private async Task<bool> IsDoneAsync(Guid scanId, IQueryable<GpuJob> jobs) =>
        await db.WallCaptures.IgnoreQueryFilters().AnyAsync(c => c.Id == scanId && c.Status == WallCaptureStatus.Imported, ct)
        && !await jobs.AnyAsync(
            j => j.Status == GpuJobStatus.Queued || j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running, ct);

    private sealed record Upload(Guid ScanId, string Name, HashSet<string> Shown);
}
