// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// The 3D model a scan proposed as its wall's first (<see cref="WallCaptureStatus.ModelProposed"/>): read it, confirm it
/// with the main surface's angle and the unsure pieces to keep (it becomes the active model, a wall without segments gets
/// one per surface, and the scan's update is prepared from the kept result), or discard it (the scan fails, its result is
/// kept, so Retry proposes it again).
/// </summary>
public sealed partial class WallScanProcessService
{
    /// <summary>Why a confirmation or a discard finds nothing to act on.</summary>
    public const string NoProposalRefusal = "This scan has no proposed 3D model waiting for confirmation.";

    /// <summary>The scan's stage after its proposal was discarded.</summary>
    public const string DiscardedStage = "The proposed 3D model was discarded. Retry proposes it again; or upload a new scan.";

    /// <summary>Why an administrator of the installation who does not administer the wall cannot confirm its model.</summary>
    public const string ConfirmNeedsWallAdmin = "An admin of this wall has to confirm its 3D model. You administer this installation, but not this wall.";

    public async Task<ScanModelProposal> GetProposalAsync(Guid wallId, Guid scanId, CancellationToken ct)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        var (_, job, model) = await ProposalAsync(db, wallId, scanId, ct);
        return ScanModelProposal.From(scanId, job.Id, model.Id, model.Json) with { ConfirmBlocked = await ConfirmBlockedAsync(db, wallId, ct) };
    }

    public async Task<ScanImportOutcome> ConfirmProposalAsync(Guid wallId, Guid scanId, ScanModelConfirmation confirmation, CancellationToken ct)
    {
        if (confirmation.AngleDeg is < 0 or > 90)
        {
            throw new ScanUploadException(ScanUploadException.BadRequest, "angleDeg must be from 0 to 90.");
        }

        await using var db = await OpenForAdminAsync(wallId, ct);
        if (await ConfirmBlockedAsync(db, wallId, ct) is { } blocked)
        {
            throw new ScanUploadException(ScanUploadException.Forbidden, blocked);
        }

        var userId = db.CurrentUserId;
        var jobId = await CaptureImportLocks.RunAsync(scanId, () => ActivateAndKeepAngleAsync(db, wallId, scanId, confirmation, ct), ct);
        logger.LogInformation("Scan {ScanId} on wall {WallId}: proposed 3D model of job {JobId} confirmed by {UserId}", scanId, wallId, jobId, userId);
        return await ImportResultAsync(jobId, userId);
    }

    public async Task DiscardProposalAsync(Guid wallId, Guid scanId, CancellationToken ct)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        await CaptureImportLocks.RunAsync(scanId, async () =>
        {
            var (capture, job, model) = await ProposalAsync(db, wallId, scanId, ct);
            db.WallGeometryModels.Remove(model);
            capture.Status = WallCaptureStatus.ProcessingFailed;
            capture.Stage = DiscardedStage;
            capture.Error = "The proposed 3D model was discarded.";
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Scan {ScanId} on wall {WallId}: proposed 3D model of job {JobId} discarded by {UserId}", scanId, wallId, job.Id, db.CurrentUserId);
            return true;
        }, ct);
    }

    /// <summary>
    /// Confirming prepares an update of the wall, and only the wall's own admins may do that: asked before the model becomes
    /// active, or the import after it would fail. Null when the reader is one.
    /// </summary>
    private static async Task<string?> ConfirmBlockedAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        await WallAdminGuard.IsWallAdminAsync(db, wallId, db.CurrentUserId, ct) ? null : ConfirmNeedsWallAdmin;

    /// <summary>As <see cref="ActivateProposalAsync"/>; the angle typed for the wall and the segments the model made are kept with the scan, for starting again.</summary>
    private async Task<Guid> ActivateAndKeepAngleAsync(BlocwerkDbContext db, Guid wallId, Guid scanId, ScanModelConfirmation confirmation, CancellationToken ct)
    {
        var before = await db.Walls.AsNoTracking().Where(w => w.Id == wallId).Select(w => w.Angle).FirstAsync(ct);
        var segmentsBefore = await db.WallSegments.Where(s => s.WallId == wallId).Select(s => s.Id).ToListAsync(ct);
        var jobId = await ActivateProposalAsync(db, wallId, scanId, confirmation, ct);
        try
        {
            var confirmed = await db.Walls.AsNoTracking().Where(w => w.Id == wallId).Select(w => w.Angle).FirstAsync(CancellationToken.None);
            new ScanJobFiles(files).RecordAngles(scanId, jobId, before, confirmed);
            var made = await db.WallSegments.Where(s => s.WallId == wallId && !segmentsBefore.Contains(s.Id)).Select(s => s.Id).ToListAsync(CancellationToken.None);
            new ScanJobFiles(files).RecordSegments(scanId, jobId, made);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The model is confirmed; only starting again could not bring the typed angle back, or would leave its segments.
            logger.LogWarning(ex, "Scan {ScanId}: the wall's angle from before or the model's segments could not be kept", scanId);
        }

        return jobId;
    }

    /// <summary>Applies the confirmation and makes the proposed model the wall's active one; answers the job to import.</summary>
    internal static async Task<Guid> ActivateProposalAsync(
        BlocwerkDbContext db, Guid wallId, Guid scanId, ScanModelConfirmation confirmation, CancellationToken ct)
    {
        var (capture, job, model) = await ProposalAsync(db, wallId, scanId, ct);
        var keep = (confirmation.KeepUnsure ?? []).Distinct(StringComparer.Ordinal).ToList();
        var offered = ScanModelProposal.From(scanId, job.Id, model.Id, model.Json).Unsure.Select(u => u.Id).ToHashSet(StringComparer.Ordinal);
        if (keep.FirstOrDefault(id => !offered.Contains(id)) is { } unknown)
        {
            throw new ScanUploadException(ScanUploadException.BadRequest, $"\"{unknown}\" is not one of the proposal's unsure pieces.");
        }

        if (await db.WallGeometryModels.AnyAsync(m => m.WallId == wallId && m.IsActive, ct))
        {
            throw new UserFacingException(ScanResultImporter.GotAModelRefusal);
        }

        if (await HasOpenUpdateAsync(db, wallId, ct))
        {
            throw new UserFacingException("Another update of this wall is open. Finish or discard it first.");
        }

        var json = ScanModelEdits.Apply(model.Json, confirmation.AngleDeg, keep);
        var (document, errors) = WallGlyphService.ParseAndValidate(json);
        if (document is null)
        {
            throw new UserFacingException($"The confirmed model is not usable: {string.Join(" ", errors)}");
        }

        var wall = await db.Walls.FirstAsync(w => w.Id == wallId, ct);
        wall.Angle = confirmation.AngleDeg ?? ScanModelEdits.SuggestedAngle(document);
        if (!await db.WallSegments.AnyAsync(s => s.WallId == wallId, ct))
        {
            db.WallSegments.AddRange(ScanModelEdits.Segments(wallId, document, wall.Angle));
        }

        var (width, height) = ScanModelEdits.Size(document.Segments.SelectMany(s => s.Facets).Select(ScanModelEdits.Front));
        model.Json = json;
        (model.WidthMm, model.HeightMm) = (width > 0 ? width : null, height > 0 ? height : null);

        // The scan is Importing from the moment the model is active: a crash before the import starts leaves it for the
        // stuck-import sweep (failed, the result kept for Retry), not queued with no job.
        capture.Status = WallCaptureStatus.Importing;
        capture.Stage = ScanResultImporter.ImportingStage;
        capture.Error = null;
        ScanImportsWaiting.Add(scanId);
        try
        {
            // The check above ran outside the swap's transaction: a model a web upload activated since is refused here, not retired.
            await WallGlyphService.SwapActiveModelAsync(
                db, wallId, document, keep: model.Id, () => model.IsActive = true, refuseIfOtherActive: ScanResultImporter.GotAModelRefusal);
        }
        catch
        {
            ScanImportsWaiting.Remove(scanId);
            throw;
        }

        return job.Id;
    }

    /// <summary>The scan waiting on its proposal, the job that made it and the proposed model; 409 when there is none.</summary>
    private static async Task<(WallCapture Capture, GpuJob Job, WallGeometryModel Model)> ProposalAsync(
        BlocwerkDbContext db, Guid wallId, Guid scanId, CancellationToken ct)
    {
        var (capture, _) = await LoadAsync(db, wallId, scanId, ct);
        var job = capture.Status == WallCaptureStatus.ModelProposed ? await LatestJobAsync(db, scanId, ct) : null;
        var source = job is null ? null : ScanResultImporter.ProposalSource(job.Id);
        var model = source is null
            ? null
            : await db.WallGeometryModels.FirstOrDefaultAsync(m => m.WallId == wallId && m.Source == source && !m.IsActive, ct);
        return model is null
            ? throw new ScanUploadException(ScanUploadException.Conflict, NoProposalRefusal)
            : (capture, job!, model);
    }
}
