// <copyright file="WallShapeRecognitionRunner.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Microsoft.EntityFrameworkCore;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Detection.Outlines;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// Hosts the background shape-recognition runs, one per wall-update session at most. A singleton so a run
/// outlives the circuit or HTTP request that started it; it reads and writes through
/// <see cref="RootDbContextFactory"/> because no user session exists by then — every authorisation check
/// happened in <see cref="WallUpdateShapeService"/> before <see cref="Launch"/>. In-process only (the app
/// is single-instance): a restart loses the live run, which the status then reports as interrupted.
/// </summary>
public sealed class WallShapeRecognitionRunner
{
    /// <summary>
    /// Runs that may outline at once, server-wide. Each is OpenCV work over full panel photos; anyone may
    /// create walls and start updates, so without a cap N walls meant N concurrent runs. Further runs
    /// queue (they count as running, and can be cancelled while they wait).
    /// </summary>
    public const int MaxConcurrentRuns = 2;

    private readonly SemaphoreSlim slots = new(MaxConcurrentRuns, MaxConcurrentRuns);
    private readonly object gate = new();
    private readonly Dictionary<Guid, (Task Task, CancellationTokenSource Cts)> runs = [];
    private readonly RootDbContextFactory factory;
    private readonly BlocwerkSettings settings;
    private readonly ILogger<WallShapeRecognitionRunner> logger;
    private readonly IHoldOutlineService? outlineService;
    private readonly IImageRecognitionGate? recognitionGate;
    private readonly IHoldOutlineBatch? outlineBatch;

    public WallShapeRecognitionRunner(
        RootDbContextFactory factory,
        BlocwerkSettings settings,
        ILogger<WallShapeRecognitionRunner> logger,
        IHoldOutlineService? outlineService = null,
        IImageRecognitionGate? recognitionGate = null,
        IHoldOutlineBatch? outlineBatch = null)
    {
        this.outlineBatch = outlineBatch;
        this.factory = factory;
        this.settings = settings;
        this.logger = logger;
        this.outlineService = outlineService;
        this.recognitionGate = recognitionGate;
    }

    /// <summary>Whether outlines can be recognised on this server (outliner present, recognition and outlines not switched off).</summary>
    public bool Available => settings.HoldDetection.Enabled && settings.HoldDetection.OutlinesEnabled && outlineService is not null;

    public bool IsRunning(Guid sessionId)
    {
        lock (gate)
        {
            return runs.ContainsKey(sessionId);
        }
    }

    /// <summary>Starts the run for the session unless one is already alive. The session must already be marked Running.</summary>
    public void Launch(Guid sessionId)
    {
        if (outlineService is null)
        {
            throw new InvalidOperationException("Outline detection is not available on this server.");
        }

        lock (gate)
        {
            if (runs.ContainsKey(sessionId))
            {
                return;
            }

            var cts = new CancellationTokenSource();
            var job = new WallShapeRecognitionJob(factory, outlineBatch ?? new SessionHoldOutlineBatch(outlineService, recognitionGate), recognitionGate, logger);
            var task = Task.Run(async () =>
            {
                var acquired = false;
                SemaphoreSlim? slot = null;
                try
                {
                    slot = await SlotForAsync(sessionId, cts.Token);
                    if (slot is not null)
                    {
                        await slot.WaitAsync(cts.Token);
                        acquired = true;
                    }

                    await job.RunAsync(sessionId, cts.Token);
                }
                catch (OperationCanceledException) when (!acquired)
                {
                    // Cancelled (skipped) while still queued: nothing ran; the caller sets the status.
                }
                finally
                {
                    if (acquired)
                    {
                        slot!.Release();
                    }

                    lock (gate)
                    {
                        runs.Remove(sessionId);
                    }

                    cts.Dispose();
                }
            });
            runs[sessionId] = (task, cts);
        }
    }

    /// <summary>The slot a run waits for; none for a wall that only uses its own runners, whose run waits for one of those.</summary>
    internal async Task<SemaphoreSlim?> SlotForAsync(Guid sessionId, CancellationToken ct)
    {
        await using var db = factory.CreateDbContext();
        var waitsOnItsOwn = await db.WallUpdateSessions.IgnoreQueryFilters()
            .AnyAsync(s => s.Id == sessionId && OwnRunners.OwnRunnersOnlyWalls.In(db).Contains(s.WallId), ct);
        return waitsOnItsOwn ? null : slots;
    }

    /// <summary>Stops a live run (no-op when none). The caller sets the resulting status.</summary>
    public void Cancel(Guid sessionId)
    {
        lock (gate)
        {
            if (runs.TryGetValue(sessionId, out var run))
            {
                run.Cts.Cancel();
            }
        }
    }

    /// <summary>Completes when the session's run (if any) has ended. For tests and graceful waits.</summary>
    public Task WhenIdleAsync(Guid sessionId)
    {
        lock (gate)
        {
            return runs.TryGetValue(sessionId, out var run) ? run.Task : Task.CompletedTask;
        }
    }
}
