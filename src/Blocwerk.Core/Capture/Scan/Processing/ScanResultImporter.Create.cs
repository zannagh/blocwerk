// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// A create job's result on a wall that still has no model: the model it made is checked (<see cref="ScanCreatedModel"/>)
/// and stored as the wall's proposed model, inactive, and the scan waits for a person to confirm it
/// (<see cref="WallCaptureStatus.ModelProposed"/>). The result stays with the job: once confirmed, it is imported as the
/// update of the now active model.
/// </summary>
public sealed partial class ScanResultImporter
{
    /// <summary>Why a create job's result is not taken once the wall has another model.</summary>
    public const string GotAModelRefusal = "The wall got a 3D model since processing started; process the scan again to update it.";

    /// <summary>The <see cref="WallGeometryModel.Source"/> of the model scan job <paramref name="jobId"/> proposed.</summary>
    public static string ProposalSource(Guid jobId) => $"scan job {jobId}";

    /// <summary>Whether <paramref name="model"/> is the proposed model of a scan that still waits for confirmation (it is activated by confirming only).</summary>
    public static async Task<bool> IsPendingProposalAsync(BlocwerkDbContext db, WallGeometryModel model)
    {
        const string prefix = "scan job ";
        if (model.IsActive || !model.Source.StartsWith(prefix, StringComparison.Ordinal) || !Guid.TryParse(model.Source[prefix.Length..], out var jobId))
        {
            return false;
        }

        return await db.GpuJobs.IgnoreQueryFilters().AnyAsync(j => j.Id == jobId && j.WallId == model.WallId)
            && await db.WallCaptures.IgnoreQueryFilters().AnyAsync(
                c => c.WallId == model.WallId && c.Status == WallCaptureStatus.ModelProposed
                    && db.GpuJobs.IgnoreQueryFilters().Any(j => j.Id == jobId && j.CaptureId == c.Id));
    }

    /// <summary>No other scan's proposed model waits on the wall: then this result is proposed (true).</summary>
    private static async Task<bool> EnsureNoOtherProposalAsync(BlocwerkDbContext db, GpuJob job, CancellationToken ct)
    {
        if (await db.WallCaptures.IgnoreQueryFilters().AnyAsync(
                c => c.WallId == job.WallId && c.Id != job.CaptureId && c.Status == WallCaptureStatus.ModelProposed, ct))
        {
            throw new UserFacingException(WallScanProcessService.ProposalWaitsRefusal);
        }

        return true;
    }

    /// <summary>
    /// Stages the model in the unpacked <paramref name="folder"/> as the wall's proposed model, replacing any inactive model an
    /// earlier job of this scan proposed. It is saved together with the scan's state (<see cref="ProposedAsync"/>), so a crash
    /// in between leaves no orphan model.
    /// </summary>
    private static async Task ProposeAsync(BlocwerkDbContext db, GpuJob job, string folder, Guid requestedBy, CancellationToken ct)
    {
        var made = ScanCreatedModel.Read(folder);
        var source = ProposalSource(job.Id);
        var scanSources = (await db.GpuJobs.IgnoreQueryFilters().Where(j => j.CaptureId == job.CaptureId).Select(j => j.Id).ToListAsync(ct))
            .Select(ProposalSource).ToList();
        db.WallGeometryModels.RemoveRange(await db.WallGeometryModels.IgnoreQueryFilters()
            .Where(m => m.WallId == job.WallId && scanSources.Contains(m.Source) && !m.IsActive).ToListAsync(ct));
        var (width, height) = ScanModelEdits.Size(made.Document.Segments.SelectMany(s => s.Facets).Select(ScanModelEdits.Front));
        db.WallGeometryModels.Add(new WallGeometryModel
        {
            WallId = job.WallId,
            Json = made.Json,
            SchemaVersion = made.Document.Version,
            Source = source,
            CreatedByUserId = requestedBy,
            IsActive = false,
            FrameSource = WallGeometryFrameSource.Features,
            WidthMm = width > 0 ? width : null,
            HeightMm = height > 0 ? height : null,
            Notes = $"Made from scan {job.CaptureId}; proposed as the wall's first model.",
        });
    }

    private async Task<ScanImportOutcome> ProposedAsync(BlocwerkDbContext db, WallCapture capture, GpuJob job, bool alreadyProposed)
    {
        capture.Status = WallCaptureStatus.ModelProposed;
        capture.Stage = ProposedStage;
        job.Error = null;
        await db.SaveChangesAsync(CancellationToken.None);
        logger.LogInformation("Scan {ScanId}: job {JobId} proposed the wall's first 3D model", capture.Id, job.Id);

        // Best-effort and after the save (the push service never throws). Once per proposal: a re-import of a scan already waiting
        // for its confirm, or one retried after a failed or cancelled import, does not tell the admins again.
        if (push is not null && !alreadyProposed && !jobFiles.ProposalNotified(capture.Id, job.Id))
        {
            await push.NotifyWallModelProposedAsync(job.WallId);
            try
            {
                jobFiles.RecordProposalNotified(capture.Id, job.Id);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The scan is proposed and saved: a marker that cannot be written must not fail it (a retry may tell the admins again).
                logger.LogWarning(ex, "Scan {ScanId}: could not record that job {JobId}'s proposal was announced", capture.Id, job.Id);
            }
        }

        return new ScanImportOutcome(capture.Id, job.Id, capture.Status, capture.Stage, null);
    }
}
