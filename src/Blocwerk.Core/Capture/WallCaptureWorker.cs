using Blocwerk.Core.Jobs.Priority;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture;

/// <summary>
/// The single consumer of <see cref="WallCaptureQueue"/>: processes one capture at a time.
/// </summary>
/// <remarks>
/// Single-instance assumption: the app runs as ONE process, so an in-memory queue plus the row
/// status is enough — two app instances would both resume the same captures. On start every capture
/// a previous process left queued or in flight is re-enqueued (oldest first) and resumes from its
/// recorded job ids; <see cref="WallCapturePipelineOptions.MaxAttempts"/> stops a capture that keeps
/// dying from looping forever. Abandoned drafts are swept at the same time.
/// </remarks>
public sealed class WallCaptureWorker(
    RootDbContextFactory dbContextFactory,
    WallCaptureQueue queue,
    WallCaptureProcessor processor,
    WallCaptureSweeper sweeper,
    ILogger<WallCaptureWorker> logger,
    Runners.GpuRunnerOptions? runnerOptions = null) : BackgroundService
{
    private readonly TimeSpan priorityStep = (runnerOptions ?? new Runners.GpuRunnerOptions()).PriorityStep;

    /// <summary>When this process started: follow-up marks older than this are a previous process's.</summary>
    private static readonly DateTimeOffset ProcessStart = new(System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime(), TimeSpan.Zero);

    /// <summary>Re-enqueues unfinished captures, removes stale drafts and stale running marks. Public for tests.</summary>
    public async Task RecoverAsync(CancellationToken ct)
    {
        try
        {
            await using var db = dbContextFactory.CreateDbContext();
            var unfinished = await db.WallCaptures
                .Where(c => c.Status == WallCaptureStatus.Queued || c.Status == WallCaptureStatus.Detecting
                            || c.Status == WallCaptureStatus.Solving || c.Status == WallCaptureStatus.Texturing
                            || c.Status == WallCaptureStatus.Splatting)
                .Select(c => new { c.Id, c.CreatedAt })
                .ToListAsync(ct);
            foreach (var capture in unfinished.OrderBy(c => c.CreatedAt))
            {
                queue.Enqueue(capture.Id);
            }

            if (unfinished.Count > 0)
            {
                logger.LogInformation("Resuming {Count} capture(s) left unfinished by a previous run", unfinished.Count);
            }

            await sweeper.SweepDraftsAsync(DateTimeOffset.UtcNow, ct);

            // A follow-up step marked running by an earlier process runs no more (the progress API must not say it does).
            var stale = await FollowUp.CaptureFollowUpChain.ClearStaleRunningAsync(dbContextFactory, ProcessStart, ct);
            if (stale > 0)
            {
                logger.LogInformation("Dropped {Count} stale running follow-up step mark(s) left by a previous run", stale);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not recover unfinished captures on startup");
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverAsync(stoppingToken);
        var intake = new OrderedIntake(
            queue.DequeueAsync,
            queue.TryDequeue,
            (id, ct) => WorkPlace.OfCaptureAsync(dbContextFactory, id, queue.Tickets.Of(id), priorityStep, logger, ct));
        while (!stoppingToken.IsCancellationRequested)
        {
            Guid captureId;
            try
            {
                captureId = await intake.NextAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                using var asked = JobAsker.Begin(queue.Tickets.Of(captureId).AskedBy);
                await processor.ProcessAsync(captureId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // ProcessAsync contains its own failures; this only keeps a DB blip from killing the host.
                logger.LogError(ex, "Capture worker failed on capture {CaptureId}; continuing", captureId);
            }
        }
    }
}
