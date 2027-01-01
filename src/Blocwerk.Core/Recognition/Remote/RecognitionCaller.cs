// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.OwnRunners;
using System.Collections.Concurrent;
using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Compute;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Recognition.Remote;

/// <summary>
/// Runs one interactive recognition job through the <see cref="RecognitionQueue"/> for the remote clients and decides by
/// <see cref="RecognitionQueueOptions.Mode"/> what a job no runner served means (nobody claimed it within the interactive
/// deadline, it failed, it could not be queued, its result is unreadable): <c>queue+fallback</c> hands it back to the app,
/// <c>queue</c> throws <see cref="ImageRecognitionUnavailableException"/> ("recognition unavailable, retry"). In
/// <c>queue+fallback</c> a job is not even queued while the recognition pod is gone
/// (<see cref="RecognitionQueueOptions.InstanceStaleAfter"/>). A background job unclaimed for
/// <see cref="RecognitionQueueOptions.BackgroundClaimWait"/> is cancelled (and in <c>queue+fallback</c> also once the pod is gone):
/// <c>queue+fallback</c> runs it in the app, <c>queue</c> throws <see cref="ImageRecognitionUnavailableException.WorkerNotRunningMessage"/>.
/// </summary>
public sealed class RecognitionCaller(RecognitionQueue queue, ILogger<RecognitionCaller> logger)
{
    private readonly ConcurrentDictionary<string, bool> unscopedKinds = new(StringComparer.Ordinal);
    private int podGoneLogged;

    /// <summary>How long a job of a wall that only uses its own runners may wait for one while its caller does.</summary>
    private static readonly TimeSpan OwnRunnerWait = TimeSpan.FromDays(7);

    /// <summary>Gets a value indicating whether the installation's recognition goes through the queue.</summary>
    private bool Installed => queue.Options.Mode != RecognitionMode.InProcess;

    /// <summary>
    /// Whether the open scope's wall sends its <paramref name="kind"/> jobs through the queue: the installation does, or one of
    /// the wall's own runners is online and offers the kind.
    /// </summary>
    public async Task<bool> QueuesAsync(string kind, CancellationToken ct, int? memoryMb = null) =>
        Installed || (RecognitionWallScope.Current is { } wallId
            && (await queue.OwnRunnerOnlineAsync(wallId, kind, ct, memoryMb) || await queue.OwnRunnersOnlyAsync(wallId, ct)));

    /// <summary>Gets the queue's options (the outline batch reads its chunking limits and run budgets here).</summary>
    internal RecognitionQueueOptions Options => queue.Options;

    /// <summary>Gets how long one wait for a background job lasts before the caller looks at the pod again.</summary>
    internal TimeSpan BackgroundSlice { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The kind's result, read by <paramref name="read"/>; null when the caller runs it in the app instead: in-process
    /// mode, no wall in scope (<see cref="RecognitionWallScope"/>), or the fallback.
    /// </summary>
    /// <typeparam name="T">The in-process result type.</typeparam>
    /// <param name="refusal">
    /// Reads why a job ended without a result: the exception when the runner did its work and the photos were the reason, so
    /// asking again cannot help; null for recognition that was not there.
    /// </param>
    public Task<T?> RunAsync<T>(
        string kind, IReadOnlyList<ComputeJobPart> parts, int? memoryMb, Func<JsonElement, T> read, CancellationToken ct,
        Func<string, Exception?>? refusal = null)
        where T : class =>
        RunAsync(kind, RecognitionLane.Interactive, null, parts, memoryMb, read, ct, refusal: refusal);

    /// <summary>
    /// Like <see cref="RunAsync{T}(string, IReadOnlyList{ComputeJobPart}, int?, Func{JsonElement, T}, CancellationToken)"/> in
    /// <paramref name="lane"/>. A job queued under <paramref name="callerKey"/> before (a restarted background run) is taken up
    /// again while it has not ended; an ended one never is, so a result that could not be read is not read again.
    /// <paramref name="claimWait"/> replaces the interactive claim wait; <paramref name="onQueued"/> hears the id of the job once queued.
    /// </summary>
    /// <typeparam name="T">The in-process result type.</typeparam>
    public async Task<T?> RunAsync<T>(
        string kind,
        RecognitionLane lane,
        string? callerKey,
        IReadOnlyList<ComputeJobPart> parts,
        int? memoryMb,
        Func<JsonElement, T> read,
        CancellationToken ct,
        int seeds = 0,
        Func<string, Exception?>? refusal = null,
        TimeSpan? claimWait = null,
        Action<Guid>? onQueued = null)
        where T : class
    {
        if (!await QueuesAsync(kind, ct, memoryMb))
        {
            return null;
        }

        if (RecognitionWallScope.Current is not { } wallId)
        {
            if (unscopedKinds.TryAdd(kind, true))
            {
                logger.LogWarning("Recognition job {Kind} has no wall in scope; it runs in the app (logged once per kind)", kind);
            }

            return null;
        }

        var ownOnly = await queue.OwnRunnersOnlyAsync(wallId, ct);
        if (!ownOnly && !await PodAliveOrNoFallbackAsync(kind, wallId, memoryMb, ct))
        {
            return null;
        }

        var (json, why) = await TryRunAsync(new RecognitionRequest(kind, lane, wallId, parts, memoryMb, callerKey, seeds,
            ownOnly ? OwnRunnerWait : claimWait, RecognitionWallScope.RequestedBy), onQueued, ct);
        if (json is not null)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                return read(document.RootElement);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException
                                           or IndexOutOfRangeException or FormatException or ArgumentException)
            {
                why = $"its result cannot be read ({ex.Message})";
            }
        }

        if (refusal?.Invoke(why) is { } refused)
        {
            throw refused;
        }

        return ownOnly || await queue.OwnRunnersOnlyAsync(wallId, ct) ? throw new OwnRunnersOnlyException() : Unserved<T>(kind, wallId, why);
    }

    /// <summary>
    /// Runs the app's own version of a recognition (<paramref name="inApp"/>) after the queue did not serve it. When it succeeds
    /// the photo of the open <see cref="RecognitionPhotoScope"/> has its unserved jobs of <paramref name="kind"/> marked done by the
    /// app, so the progress API does not report a cancelled job for a photo whose holds were found; when it throws nothing is marked.
    /// </summary>
    /// <typeparam name="TResult">The in-process result type.</typeparam>
    public async Task<TResult> InAppAsync<TResult>(string kind, Func<Task<TResult>> inApp)
    {
        // The jobs this run replaces ended just before it started: older ones of the same photo are another request's.
        var endedSince = queue.Now - RecognitionQueue.DoneInAppWindow;
        var result = await inApp();
        if (RecognitionPhotoScope.CallerKey is { } key)
        {
            if (RecognitionWallScope.Current is not { } wallId)
            {
                logger.LogWarning("Recognition {Kind} done in the app without a wall in scope: its unserved jobs are not marked", kind);
                return result;
            }

            try
            {
                await queue.MarkDoneInAppAsync(key, kind, wallId, endedSince, CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Progress display only: the work itself succeeded, so a failed mark must not fail the caller.
                logger.LogWarning(ex, "Could not mark recognition {Kind} as done in the app", kind);
            }
        }

        return result;
    }

    /// <summary>
    /// False in <c>queue+fallback</c> while the pod is gone (logged once until it is back) and no own runner of the wall is
    /// online: the app runs the job.
    /// </summary>
    private async Task<bool> PodAliveOrNoFallbackAsync(string kind, Guid wallId, int? memoryMb, CancellationToken ct)
    {
        if (queue.Options.Mode != RecognitionMode.QueueWithFallback || await queue.InstanceRunnerAliveAsync(ct)
            || await queue.OwnRunnerOnlineAsync(wallId, kind, ct, memoryMb))
        {
            Interlocked.Exchange(ref podGoneLogged, 0);
            return true;
        }

        if (Interlocked.Exchange(ref podGoneLogged, 1) == 0)
        {
            logger.LogWarning(
                "The recognition pod has not been seen for {Seconds} s; recognition ({Kind} and later jobs) runs in the app until it is back",
                queue.Options.InstanceStaleAfter.TotalSeconds, kind);
        }

        return false;
    }

    /// <summary>The jobs queued under <paramref name="callerKeyPrefix"/> that have not ended.</summary>
    internal Task<List<RecognitionJob>> LiveJobsAsync(string callerKeyPrefix, CancellationToken ct) => queue.FindLiveByCallerKeyPrefixAsync(callerKeyPrefix, ct);

    /// <summary>Cancels a job (queued or running) of this caller.</summary>
    internal Task<bool> CancelAsync(Guid jobId, string reason) => queue.CancelAsync(jobId, reason, CancellationToken.None);

    /// <summary>Cancels a job of this caller that no runner has claimed yet; a claimed one is left to finish.</summary>
    internal Task<bool> CancelQueuedAsync(Guid jobId, string reason) => queue.CancelQueuedAsync(jobId, reason, CancellationToken.None);

    private async Task<(string? ResultJson, string Why)> TryRunAsync(RecognitionRequest request, Action<Guid>? onQueued, CancellationToken ct)
    {
        var queued = request.CallerKey is { } key ? await queue.FindByCallerKeyAsync(key, ct) : null;
        if (queued is null || RecognitionQueue.IsOver(queued.Status))
        {
            try
            {
                queued = await queue.EnqueueAsync(request, ct);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or CaptureFailedException or DbUpdateException)
            {
                return (null, $"it could not be queued ({ex.Message})");
            }
        }

        onQueued?.Invoke(queued.Id);
        var job = request.Lane == RecognitionLane.Interactive ? await queue.WaitAsync(queued.Id, ct) : await WaitInBackgroundAsync(queued.Id, ct);
        return job switch
        {
            null => (null, "the job is gone"),
            { Status: GpuJobStatus.Succeeded, ResultJson: { } json } => (json, string.Empty),
            _ => (null, job.Error ?? $"it ended {job.Status} without a result"),
        };
    }

    /// <summary>Waits for a background job in slices, until it ends or <see cref="GiveUpAsync"/> cancels it.</summary>
    private async Task<RecognitionJob?> WaitInBackgroundAsync(Guid jobId, CancellationToken ct)
    {
        while (true)
        {
            using var slice = CancellationTokenSource.CreateLinkedTokenSource(ct);
            slice.CancelAfter(BackgroundSlice);
            try
            {
                return await queue.WaitAsync(jobId, slice.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // A background job stays queued when its waiter stops; look at the pod.
            }

            if (await queue.FindAsync(jobId, ct) is { Status: GpuJobStatus.Queued } row && await GiveUpAsync(row, ct))
            {
                return await queue.FindAsync(jobId, CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// Cancels a still queued background job that will not be done in time. With no runner of the server's (in
    /// <c>inprocess</c>, or <c>queue+fallback</c> with the pod gone) that is once nobody is going to take it, and the app runs
    /// it. Otherwise it is one nobody claimed for <see cref="RecognitionQueueOptions.BackgroundClaimWait"/> while no runner
    /// that may take it is online (jobs of a higher priority may pass it for longer); in <c>queue</c> that throws: the
    /// recognition worker is not running.
    /// </summary>
    private async Task<bool> GiveUpAsync(RecognitionJob row, CancellationToken ct)
    {
        if (await queue.OwnRunnersOnlyAsync(row.WallId, ct))
        {
            // It waits for one of the wall's own runners, however long that takes.
            return false;
        }

        var appOnly = await queue.NoServerWorkerAsync(ct);
        if (appOnly)
        {
            if (await queue.SomebodyWillTakeAsync(row, ct))
            {
                return false;
            }
        }
        else if (row.Attempts > 0 || queue.Now - row.CreatedAt <= queue.Options.BackgroundClaimWait || await queue.RunnerOnlineForAsync(row, ct))
        {
            return false;
        }

        var why = appOnly ? "no runner is free to take it" : $"no recognition runner took it within {queue.Options.BackgroundClaimWait.TotalMinutes:0} minutes";
        logger.LogWarning("Background recognition job {JobId} ({Kind}) for wall {WallId} has waited too long, cancelling it: {Reason}", row.Id, row.Kind, row.WallId, why);
        if (!await queue.CancelQueuedAsync(row.Id, why, CancellationToken.None))
        {
            // A runner claimed it between the look and the cancel: it is waited for after all.
            return false;
        }

        return FallsBack ? true : throw new ImageRecognitionUnavailableException(ImageRecognitionUnavailableException.WorkerNotRunningMessage);
    }

    /// <summary>Whether the app may do an unserved job itself: always, but not in <c>queue</c>.</summary>
    private bool FallsBack => queue.Options.Mode != RecognitionMode.Queue;

    private T? Unserved<T>(string kind, Guid wallId, string why)
        where T : class
    {
        if (FallsBack)
        {
            logger.LogWarning("Recognition job {Kind} for wall {WallId} was not served: {Reason}; running it in the app instead", kind, wallId, why);
            return null;
        }

        logger.LogWarning("Recognition job {Kind} for wall {WallId} was not served: {Reason}; recognition unavailable", kind, wallId, why);
        throw new ImageRecognitionUnavailableException(ImageRecognitionUnavailableException.QueueMessage);
    }
}
