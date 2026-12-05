// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Runners;

/// <summary>
/// The trained splat arrives: one upload per job and <see cref="GpuRunnerOptions.MaxConcurrentUploads"/> server-wide,
/// only while the capture store has <see cref="GpuRunnerOptions.MinFreeDiskBytes"/> free. It is streamed to the capture
/// store under a size cap (the deploy gate is held while it streams; a gzip body is decoded on the fly, the cap counts
/// the decoded bytes, and a body that inflates past a sane ratio is stopped at once), content-checked, then handed
/// back to the capture pipeline, which finishes it on the server (crop, cleanup, export, level-of-detail ladder) and
/// installs it.
/// </summary>
public sealed partial class GpuJobQueue
{
    private const int MaxStatsBytes = 8 * 1024;

    /// <summary>How often a delivered result is handed back while the splat worker cannot finish it.</summary>
    private static readonly TimeSpan FinishRetryInterval = TimeSpan.FromMinutes(15);

    /// <summary>After this long an unfinished delivered result is given up.</summary>
    private static readonly TimeSpan FinishGiveUp = TimeSpan.FromHours(24);

    /// <summary>Whether the delivered result of <paramref name="job"/> waited for the splat worker longer than the give-up time.</summary>
    public bool FinishGivenUp(GpuJob job) => job.CompletedAt is { } done && done < Now - FinishGiveUp;

    public async Task<RunnerJobOutcome> AcceptResultAsync(
        GpuRunner runner, Guid jobId, Stream body, string? contentEncoding, string? statsJson, CancellationToken ct)
    {
        var encoding = contentEncoding?.Trim().ToLowerInvariant();
        if (encoding is not (null or "" or "identity" or "gzip"))
        {
            return RunnerJobOutcome.UnsupportedEncoding;
        }

        var (found, claimed) = await FindClaimedAsync(runner, jobId, ct);
        if (found != RunnerJobOutcome.Ok || claimed is null)
        {
            return found;
        }

        using var slot = uploads.TryAcquire(jobId, out var busy);
        if (slot is null)
        {
            logger.LogWarning("Runner {RunnerId} upload for GPU job {JobId} refused: {Reason}", runner.Id, jobId, busy);
            return busy;
        }

        if (FreeBytes() is { } free && free < options.MinFreeDiskBytes)
        {
            logger.LogWarning("Runner {RunnerId} upload for GPU job {JobId} refused: only {Free} bytes free", runner.Id, jobId, free);
            return RunnerJobOutcome.InsufficientStorage;
        }

        var cap = options.MaxUploadBytes(claimed.Kind);
        var (stored, refused) = await StoreUploadAsync(runner, jobId, body, encoding == "gzip", ct, cap);
        if (stored is null)
        {
            return refused;
        }

        var format = claimed.Kind switch
        {
            GpuJobKind.Textures => ValidateStoredTextures(stored, runner, jobId),
            GpuJobKind.DetectHolds => ValidateStoredHolds(stored, runner, jobId),
            GpuJobKind.RegisterPanels => ValidateStoredPanels(stored, runner, jobId),
            GpuJobKind.SplatPrepare or GpuJobKind.SplatFinish => ValidateStoredCompute(stored, runner, jobId, cap),
            GpuJobKind.ProcessScan => ValidateStoredScan(stored, runner, jobId),
            _ => ValidateStored(stored, runner, jobId),
        };
        if (format is null)
        {
            files.Delete(stored);
            return RunnerJobOutcome.Invalid;
        }

        return await CompleteAsync(runner, jobId, stored, format, CleanStats(statsJson), ct);
    }

    /// <summary>
    /// Hands a delivered but not yet installed result back to the capture pipeline, when there is one (the processor
    /// calls this after it finished a capture as "waiting for a runner", in case the result beat it).
    /// </summary>
    public async Task ResumeIfDeliveredAsync(Guid captureId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var delivered = await db.GpuJobs.Where(
                j => j.CaptureId == captureId && j.Status == GpuJobStatus.Succeeded && j.InstalledAt == null
                     && (j.Kind == GpuJobKind.Splat || j.Kind == GpuJobKind.SplatPrepare || j.Kind == GpuJobKind.SplatFinish))
            .Select(j => (GpuJobKind?)j.Kind).FirstOrDefaultAsync(ct);
        if (delivered is { } kind)
        {
            await HandBackAsync(db, captureId, kind, ct);
        }
    }

    /// <summary>The runner's stats header if it is a small flat JSON object; anything else is dropped.</summary>
    internal static string? CleanStats(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxStatsBytes)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || doc.RootElement.EnumerateObject().Any(p => p.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array && p.Name != "retries"))
            {
                return null;
            }

            return doc.RootElement.GetRawText();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Free bytes of the capture store's drive, or null when unknown.</summary>
    private long? FreeBytes() =>
        files.ResolvePhysicalPath("probe") is { } probe && Path.GetDirectoryName(probe) is { } dir ? disk.FreeBytes(dir) : null;

    private async Task<(string? Stored, RunnerJobOutcome Refused)> StoreUploadAsync(
        GpuRunner runner, Guid jobId, Stream body, bool gzip, CancellationToken ct, long? maxBytes = null)
    {
        var cap = maxBytes ?? options.MaxResultBytes;
        using var hold = busyGate?.Hold(DeployBusyWork.RunnerResultUpload);
        await using var encoded = gzip ? new CountingReadStream(body) : null;
        await using var decoded = encoded is null ? null : new GZipStream(encoded, CompressionMode.Decompress, leaveOpen: true);
        await using var guarded = new GuardedUploadStream(decoded ?? body, encoded, options, FreeBytes);
        try
        {
            return (await files.SaveStreamAsync(guarded, ".upl", cap, ct), RunnerJobOutcome.Ok);
        }
        catch (CaptureFileTooLargeException)
        {
            logger.LogWarning("Runner {RunnerId} sent an upload over {Max} bytes for GPU job {JobId}", runner.Id, cap, jobId);
            return (null, RunnerJobOutcome.TooLarge);
        }
        catch (RunnerUploadRefusedException ex)
        {
            logger.LogWarning("Runner {RunnerId} upload for GPU job {JobId} stopped: {Reason}", runner.Id, jobId, ex.Message);
            return (null, ex.Outcome);
        }
        catch (InvalidDataException ex)
        {
            logger.LogWarning("Runner {RunnerId} sent an unreadable gzip body for GPU job {JobId}: {Reason}", runner.Id, jobId, ex.Message);
            return (null, RunnerJobOutcome.Invalid);
        }
    }

    private string? ValidateStoredTextures(string stored, GpuRunner runner, Guid jobId)
    {
        try
        {
            var path = files.ResolvePhysicalPath(stored) ?? throw new InvalidDataException("The upload was not stored.");
            RunnerTexturesResult.Validate(path, options.MaxResultBytes);
            return RunnerTexturesResult.Format;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or EndOfStreamException)
        {
            logger.LogWarning("Runner {RunnerId} sent an invalid textures result for GPU job {JobId}: {Reason}", runner.Id, jobId, ex.Message);
            return null;
        }
    }

    private string? ValidateStored(string stored, GpuRunner runner, Guid jobId)
    {
        try
        {
            var path = files.ResolvePhysicalPath(stored) ?? throw new InvalidDataException("The upload was not stored.");
            return SplatResultFormat.Validate(path, options.MaxResultSplats);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or EndOfStreamException or OverflowException)
        {
            logger.LogWarning("Runner {RunnerId} sent an invalid result for GPU job {JobId}: {Reason}", runner.Id, jobId, ex.Message);
            return null;
        }
    }

    /// <summary>Conditional: only a job this runner still holds becomes Succeeded (a sweep or a cancel may have won the race).</summary>
    private async Task<RunnerJobOutcome> CompleteAsync(
        GpuRunner runner, Guid jobId, string stored, string format, string? stats, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var now = Now;
        var retryAt = now + FinishRetryInterval;
        long? bytes = files.ResolvePhysicalPath(stored) is { } p ? new FileInfo(p).Length : null;
        var owner = await db.GpuJobs.Where(j => j.Id == jobId).Select(j => new { j.Kind, j.WallId }).FirstAsync(ct);
        var kind = owner.Kind;
        var updated = await db.GpuJobs
            .Where(j => j.Id == jobId && j.ClaimedByRunnerId == runner.Id
                        && (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running))
            .ExecuteUpdateAsync(
                s => s.SetProperty(j => j.Status, GpuJobStatus.Succeeded)
                    .SetProperty(j => j.ResultPath, stored)
                    .SetProperty(j => j.ResultFormat, format)
                    .SetProperty(j => j.ResultBytes, bytes)
                    .SetProperty(j => j.ResultStatsJson, stats)
                    .SetProperty(j => j.Progress, 1)
                    .SetProperty(j => j.Stage, DeliveredStage(kind))
                    .SetProperty(j => j.LeaseExpiresAt, retryAt)
                    .SetProperty(j => j.CompletedAt, now)
                    .SetProperty(j => j.Error, (string?)null),
                ct);
        if (updated == 0)
        {
            // Cancelled, requeued or taken away while the upload streamed.
            files.Delete(stored);
            return RunnerJobOutcome.Gone;
        }

        PulseJob(owner.WallId, jobId, 1, ended: true);
        var captureId = await db.GpuJobs.Where(j => j.Id == jobId).Select(j => j.CaptureId).FirstAsync(ct);
        logger.LogInformation(
            "Runner {RunnerId} ({Name}) delivered GPU job {JobId}: {Format}, {Bytes} bytes", runner.Id, runner.Name, jobId, format, bytes);
        if (kind == GpuJobKind.Textures)
        {
            NotifyTextures(captureId);
            return RunnerJobOutcome.Ok;
        }

        if (kind == GpuJobKind.RegisterPanels)
        {
            await InstallPanelPosesAsync(db, jobId, now, ct);
            return RunnerJobOutcome.Ok;
        }

        if (kind == GpuJobKind.DetectHolds)
        {
            // The hold search that queued it is polling for it; nothing goes back to the capture pipeline.
            return RunnerJobOutcome.Ok;
        }

        if (kind == GpuJobKind.ProcessScan)
        {
            // Checked in full and imported off the request; the sweep offers it again if that is lost.
            ScanJobFiles.Drop(captureId);
            scanResults?.Offer(jobId);
            return RunnerJobOutcome.Ok;
        }

        await HandBackAsync(db, captureId, kind, ct);
        return RunnerJobOutcome.Ok;
    }

    /// <summary>
    /// The capture (finished as "Model ready" while the runner trained) goes back to the photo-real stage, exactly
    /// like a retrain: its model and any older view stay live until the new view is stored. A capture parked in
    /// <see cref="WallCaptureStatus.Solving"/> (waiting for a runner's reconstruction) is only woken, and only for the
    /// <see cref="GpuJobKind.SplatPrepare"/> job it waits for.
    /// </summary>
    private async Task<bool> HandBackAsync(BlocwerkDbContext db, Guid captureId, GpuJobKind kind, CancellationToken ct)
    {
        var capture = await db.WallCaptures.FirstOrDefaultAsync(c => c.Id == captureId, ct);
        if (capture is { Status: WallCaptureStatus.Succeeded or WallCaptureStatus.SucceededWithoutTextures or WallCaptureStatus.SucceededWithoutSplat })
        {
            capture.Error = WallCaptureService.TexturePart(capture.Error);
            capture.Status = WallCaptureStatus.Splatting;
            capture.Stage = "Photo-real view: finishing on the server";
            capture.Progress = 0.96;
            capture.Attempts = 0;
            capture.CompletedAt = null;
            await db.SaveChangesAsync(ct);
        }
        else if (capture is not { Status: WallCaptureStatus.Splatting }
                 && !(capture is { Status: WallCaptureStatus.Solving } && kind == GpuJobKind.SplatPrepare))
        {
            // Splatting: the processor is mid-view. Solving: a markerless capture parked until a runner reconstructs it.
            return false;
        }

        captureQueue.Enqueue(captureId);
        return true;
    }
}
