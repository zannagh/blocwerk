// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Capture.FollowUp;
using Blocwerk.Core.Compute;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture;

/// <summary>
/// Rendering a finished capture's wall textures again (<see cref="WallCaptureService.RerenderTexturesAsync"/>), beside
/// the capture worker (<see cref="WallTextureRerenderWorker"/>): only the textures job for the capture's active model,
/// tracked on <see cref="WallCapture.TexturesJobId"/> (<see cref="CaptureTextureOutcome.RerenderMark"/>). The capture's
/// status, stage and photo-real state (splat job, GPU jobs) are never touched, so a running photo-real stage goes on;
/// only the texture half of <c>Error</c> changes. New textures re-place the holds (the chain's step that reads them).
/// </summary>
public sealed partial class WallCaptureProcessor
{
    /// <summary>Runs the capture's pending texture re-render (no-op without one). Cancellation leaves it to resume.</summary>
    public Task RerenderTexturesAsync(Guid captureId, CancellationToken ct) =>
        RunOnceAsync(rerendering, captureId, () => RerenderOnceAsync(captureId, ct));

    private async Task RerenderOnceAsync(Guid captureId, CancellationToken ct)
    {
        if (await RerenderTargetAsync(captureId, ct) is not { } target)
        {
            await ResumeRederiveAsync(captureId, ct);
            return;
        }

        if (!target.OnRunner && await ServerMayNotAsync(captureId, ct))
        {
            // Queued before the wall was switched to its own runners.
            await EndRerenderAsync(captureId, target.ModelId, null, OwnRunnersOnlyException.NoCapture, ct);
            return;
        }

        var rendered = false;
        if (target.OnRunner)
        {
            rendered = await RerenderOnRunnerAsync(captureId, target, ct);
        }
        else
        {
            await RedoCountedAsync(
                captureId, async () => rendered = await RenderAndEndAsync(captureId, target.ModelId, target.JobId, target.Quality, ct), ct);

            // Too big for the host's worker: it went to a 3D runner instead (queued now, installed when delivered).
            if (!rendered && await RerenderTargetAsync(captureId, ct) is { OnRunner: true } deferred)
            {
                await RerenderOnRunnerAsync(captureId, deferred, ct);
            }
        }

        if (rendered && followUps is not null)
        {
            await followUps.RerunAsync(captureId, PlaceHoldsFollowUpStep.StepKey, ct);
            await followUps.RunMissingAsync(captureId, ct);
        }
    }

    private async Task<bool> ServerMayNotAsync(Guid captureId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        return await OwnRunnersOnlyWalls.AppliesToCaptureAsync(db, captureId, ct);
    }

    /// <summary>
    /// Finishes the follow-ups of a model that was solved again before re-solves were retired and that a previous process
    /// left unfinished (the record is still marked <see cref="CaptureFollowUpRecord.Rederive"/>). A pending texture
    /// re-render finishes them itself once it is done.
    /// </summary>
    private async Task ResumeRederiveAsync(Guid captureId, CancellationToken ct)
    {
        if (followUps is null)
        {
            return;
        }

        await using (var db = dbContextFactory.CreateDbContext())
        {
            var textures = await db.WallCaptures.AsNoTracking().Where(c => c.Id == captureId).Select(c => c.TexturesJobId).FirstOrDefaultAsync(ct);
            if (CaptureTextureOutcome.IsRerendering(textures))
            {
                return;
            }
        }

        await followUps.RunMissingAsync(captureId, ct);
    }

    /// <summary>Renders the textures and clears the mark with the outcome; true when they were made.</summary>
    private async Task<bool> RenderAndEndAsync(
        Guid captureId, Guid modelId, string? existingJobId, TextureQuality quality, CancellationToken ct)
    {
        string? jobId;
        try
        {
            jobId = await RenderTexturesAgainAsync(captureId, modelId, existingJobId, quality, ct);
        }
        catch (CaptureNeedsMoreMemoryException) when (RunnersOn)
        {
            await DeferTexturesToRunnerAsync(captureId, quality, ct);
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Rendering the textures of capture {CaptureId} again failed", captureId);
            var reason = ex switch
            {
                DbUpdateException => "they could not be saved.",
                CaptureFailedException or ComputeJobException or InvalidDataException or IOException => ex.Message,
                _ => "something went wrong on the server.",
            };
            await EndRerenderAsync(captureId, modelId, null, $"The 3D model is active, but its textures could not be made: {reason}", ct);
            return false;
        }

        await EndRerenderAsync(captureId, modelId, jobId, null, ct);
        logger.LogInformation("Textures of capture {CaptureId} rendered again (job {JobId})", captureId, jobId);
        return true;
    }

    private async Task<string> RenderTexturesAgainAsync(
        Guid captureId, Guid modelId, string? existingJobId, TextureQuality quality, CancellationToken ct)
    {
        var client = computeClients.Get(ComputeServiceKind.Geometry);
        if (!client.IsConfigured)
        {
            throw new CaptureFailedException("the 3D computation service is not configured on this server.");
        }

        var status = await RunJobAsync(
            existingJobId,
            () => SubmitTexturesAsync(captureId, modelId, client, ct, quality),
            (jobId, save) => UpdateAsync(captureId, c => c.TexturesJobId = CaptureTextureOutcome.Mark(quality, jobId), save),
            client,
            new JobStage(captureId, WallCaptureStatus.Texturing, 0, 1, "Rendering wall textures", Silent: true),
            ct);
        await StoreTexturesAsync(captureId, modelId, status, client, ct, silent: true);
        return status.JobId!;
    }

    /// <summary>A pending re-render: the model, the submitted job (a compute job, or a GPU job when <see cref="OnRunner"/>) and the quality.</summary>
    private sealed record RerenderTarget(Guid WallId, Guid ModelId, string? JobId, TextureQuality Quality, bool OnRunner);

    /// <summary>The model and the submitted job of a pending re-render; null (and the mark dropped) when it may not run.</summary>
    private async Task<RerenderTarget?> RerenderTargetAsync(Guid captureId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var capture = await db.WallCaptures.AsNoTracking().FirstOrDefaultAsync(c => c.Id == captureId, ct);
        if (capture is null || !CaptureTextureOutcome.IsRerendering(capture.TexturesJobId))
        {
            return null;
        }

        // The capture's own run deferred its textures to a 3D runner and is still going: the mark waits until it has ended.
        if (capture.Status == WallCaptureStatus.Texturing && CaptureTextureOutcome.RerenderOnRunner(capture.TexturesJobId))
        {
            return null;
        }

        var modelId = capture.GeometryModelId;
        var active = modelId is not null
            && await db.WallGeometryModels.AnyAsync(m => m.Id == modelId && m.WallId == capture.WallId && m.IsActive, ct);
        if (!active || !WallCaptureService.MayRerenderTextures(capture.Status))
        {
            logger.LogInformation("Capture {CaptureId}: its textures are not rendered again (its model is no longer active)", captureId);
            await ClearMarkAsync(captureId, c => c.TexturesJobId = null, ct);
            await UpdateRecordAsync(captureId, r => r with { RerenderStarts = 0 }, ct);
            return null;
        }

        return new RerenderTarget(
            capture.WallId, modelId!.Value, CaptureTextureOutcome.RerenderJobId(capture.TexturesJobId), CaptureTextureOutcome.RerenderQuality(capture.TexturesJobId),
            CaptureTextureOutcome.RerenderOnRunner(capture.TexturesJobId));
    }

    /// <summary>
    /// Records the outcome on the row as it is now (the photo-real stage may have moved it on meanwhile). A failed
    /// refresh of textures that still exist keeps them and says so in a note instead of calling the model untextured.
    /// </summary>
    private async Task EndRerenderAsync(Guid captureId, Guid modelId, string? jobId, string? textureError, CancellationToken ct)
    {
        bool kept;
        await using (var db = dbContextFactory.CreateDbContext())
        {
            kept = textureError is not null && await db.WallGeometryTextures.AnyAsync(t => t.GeometryModelId == modelId, ct);
        }

        await ClearMarkAsync(
            captureId,
            c =>
            {
                c.TexturesJobId = jobId;
                if (!kept)
                {
                    CaptureTextureOutcome.Apply(c, textureError);
                }
            },
            ct);
        if (kept)
        {
            await NoteAsync(
                captureId, $"Rendering the wall textures again failed ({textureError}); the previous textures stay.", ct, r => r with { RerenderStarts = 0 });
        }
        else
        {
            await UpdateRecordAsync(captureId, r => r with { RerenderStarts = 0 }, ct);
        }
    }
}
