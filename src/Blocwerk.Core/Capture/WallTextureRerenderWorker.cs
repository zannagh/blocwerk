// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Jobs.Priority;
using Blocwerk.Core.Capture.FollowUp;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture;

/// <summary>
/// The single consumer of <see cref="WallTextureRerenderQueue"/>: renders wall textures again one capture at a time
/// (<see cref="WallCaptureProcessor.RerenderTexturesAsync"/>), beside the capture worker, which may be busy with an
/// hour-long photo-real training. On start, and whenever it was idle for a while (<see cref="CaptureRedoRescan"/>), it
/// re-enqueues every re-render left marked that no run is working on. On start it also re-enqueues every capture whose
/// model was solved again (before re-solves were retired) and whose follow-ups a previous process left unfinished
/// (at most <see cref="CaptureFollowUpChain.MaxRecoveries"/> starts in a row).
/// </summary>
public sealed class WallTextureRerenderWorker(
    WallTextureRerenderQueue queue,
    WallCaptureProcessor processor,
    RootDbContextFactory dbContextFactory,
    ILogger<WallTextureRerenderWorker> logger,
    WallCapturePipelineOptions? options = null,
    CaptureFollowUpChain? chain = null)
    : BackgroundService
{
    private readonly TimeSpan idle = (options ?? new WallCapturePipelineOptions()).RedoRescanInterval;

    /// <summary>Queues every marked re-render no run is working on. Public for tests.</summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many were queued.</returns>
    public async Task<int> RequeueStuckAsync(CancellationToken ct)
    {
        var stuck = await CaptureRedoRescan.StuckAsync(dbContextFactory, processor, ct);
        stuck.ForEach(id => queue.Enqueue(id));
        return stuck.Count;
    }

    /// <summary>Queues every capture whose re-derive follow-ups a previous process left unfinished. Public for tests.</summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many were queued.</returns>
    public async Task<int> RecoverRederiveAsync(CancellationToken ct)
    {
        List<Guid> marked;
        await using (var db = dbContextFactory.CreateDbContext())
        {
            marked = await db.WallCaptures
                .Where(c => c.FollowUpJson != null && c.FollowUpJson.Contains(CaptureFollowUpRecord.RederiveMarker))
                .Select(c => c.Id)
                .ToListAsync(ct);
        }

        var queued = 0;
        foreach (var captureId in marked)
        {
            if (chain is null || await chain.MayRecoverAsync(captureId, CaptureFollowUpRecoveryKind.Rederive, ct))
            {
                queue.Enqueue(captureId);
                queued++;
            }
        }

        return queued;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await TryRequeueAsync(stoppingToken);
        await TryRecoverRederiveAsync(stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            Guid captureId;
            try
            {
                if (await CaptureRedoRescan.NextAsync(queue.DequeueAsync, idle, stoppingToken) is not { } next)
                {
                    await TryRequeueAsync(stoppingToken);
                    continue;
                }

                captureId = next;
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                using var asked = JobAsker.Begin(queue.Tickets.Of(captureId).AskedBy);
                await processor.RerenderTexturesAsync(captureId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Rendering the textures of capture {CaptureId} again failed; continuing", captureId);
            }
        }
    }

    private async Task TryRecoverRederiveAsync(CancellationToken ct)
    {
        try
        {
            await RecoverRederiveAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not recover re-derive follow-ups on startup");
        }
    }

    private async Task TryRequeueAsync(CancellationToken ct)
    {
        try
        {
            await RequeueStuckAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not look for texture re-renders left marked");
        }
    }
}
