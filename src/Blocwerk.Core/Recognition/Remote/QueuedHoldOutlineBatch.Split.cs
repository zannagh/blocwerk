// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition.Live;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Recognition.Remote;

/// <summary>
/// The split of a big batch over several recognition processes: every chunk is its own job, run at the same time, and the
/// outlines are merged back in the seed order of the call.
/// </summary>
public sealed partial class QueuedHoldOutlineBatch
{
    private const string UnservedReason = "a sibling outline job was not served; the app outlines the rest";

    private async Task<HoldOutlineBatchResult?> RunSplitAsync(
        RecognitionLane lane,
        string? callerKey,
        byte[] photo,
        (int Width, int Height) size,
        IReadOnlyList<HoldSeed> seeds,
        HoldOutlineBatchOptions options,
        IReadOnlyList<int[]> chunks,
        bool live,
        CancellationToken ct)
    {
        logger?.LogInformation(
            "Outlining {Seeds} seeds as {Chunks} jobs for {Processes} recognition processes", seeds.Count, chunks.Count, claimants?.OutlineProcesses(RecognitionParts.MemoryMb([photo], together: false)) ?? 0);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var jobs = new ConcurrentDictionary<int, Guid>();
        var unserved = new StrongBox<bool>();
        var tasks = new Task<HoldOutlineBatchResult?>[chunks.Count];
        var earlier = TimeSpan.Zero;
        var queued = chunks.Select(_ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
        for (var i = 0; i < chunks.Count; i++)
        {
            // The waiting is concurrent, but chunk i's job row exists before chunk i + 1's, so the runner claims them in chunk order.
            if (i > 0)
            {
                await Task.WhenAny(queued[i - 1].Task, tasks[i - 1]);
            }

            var index = i;
            var part = chunks[i].Select(x => seeds[x]).ToList();

            // One worker takes the chunks in turn, so chunk i may wait for the run budgets of the chunks before it.
            TimeSpan? claimWait = lane == RecognitionLane.Interactive && i > 0 ? caller.Options.InteractiveClaimWait + earlier : null;
            tasks[i] = RunChunkAsync(lane, callerKey, photo, size.Width, size.Height, part, options, claimWait, id =>
                {
                    Queued(jobs, unserved, index, id);
                    queued[index].TrySetResult();
                },
                stop.Token);
            earlier += caller.Options.RunOf(RecognitionKinds.OutlineHolds, RecognitionLane.Interactive, 0, part.Count);
        }

        HoldOutlineBatchResult?[] results;
        try
        {
            results = await AwaitChunksAsync(
                tasks, jobs, unserved, stop, (i, served) => ShowPart(live, chunks[i], served), ct);
        }
        catch when (lane == RecognitionLane.Background && !ct.IsCancellationRequested)
        {
            // A failed split must not leave its chunks behind. The caller's own cancel (a shutdown) leaves them: a background
            // batch is found again by its key and taken up as it was cut (ResumePlanAsync).
            foreach (var id in jobs.Values)
            {
                await caller.CancelAsync(id, "the outline batch it belongs to ended");
            }

            throw;
        }

        return await MergeAsync(photo, size, seeds, options, chunks, results, live, ct);
    }

    /// <summary>A chunk's job is queued: remembered, and cancelled at once when a sibling was already left unserved.</summary>
    private void Queued(ConcurrentDictionary<int, Guid> jobs, StrongBox<bool> unserved, int chunk, Guid id)
    {
        jobs[chunk] = id;
        if (unserved.Value)
        {
            _ = caller.CancelQueuedAsync(id, UnservedReason).ContinueWith(
                t => logger?.LogWarning(t.Exception, "Could not cancel the unserved outline job {JobId}", id),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
        }
    }

    /// <summary>
    /// Waits for every chunk. The first failure (a strict queue's "unavailable") cancels the rest and is rethrown once they ended;
    /// the first chunk the queue did not serve cancels the siblings no runner claimed yet, so they do not wait out their claim wait.
    /// </summary>
    private async Task<HoldOutlineBatchResult?[]> AwaitChunksAsync(
        Task<HoldOutlineBatchResult?>[] tasks,
        ConcurrentDictionary<int, Guid> jobs,
        StrongBox<bool> unserved,
        CancellationTokenSource stop,
        Action<int, HoldOutlineBatchResult> served,
        CancellationToken ct)
    {
        var results = new HoldOutlineBatchResult?[tasks.Length];
        var open = Enumerable.Range(0, tasks.Length).ToList();
        Exception? failure = null;
        while (open.Count > 0)
        {
            var done = await Task.WhenAny(open.Select(i => tasks[i]));
            var chunk = open.First(i => tasks[i] == done);
            open.Remove(chunk);
            try
            {
                results[chunk] = await done;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                continue;
            }
            catch (Exception ex)
            {
                failure ??= ex;
                await stop.CancelAsync();
                continue;
            }

            if (results[chunk] is { } result)
            {
                served(chunk, result);
            }
            else if (!unserved.Value)
            {
                unserved.Value = true;
                await CancelUnclaimedAsync(open, jobs);
            }
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }

        ct.ThrowIfCancellationRequested();
        return results;
    }

    private static void ShowPart(bool live, int[] part, HoldOutlineBatchResult result)
    {
        if (live)
        {
            RecognitionPreviewScope.Current?.Outlined(part, result.Outlines);
        }
    }

    private async Task CancelUnclaimedAsync(List<int> open, ConcurrentDictionary<int, Guid> jobs)
    {
        foreach (var chunk in open)
        {
            if (jobs.TryGetValue(chunk, out var id))
            {
                await caller.CancelQueuedAsync(id, UnservedReason);
            }
        }
    }

    /// <summary>
    /// The served chunks in seed order; what the queue did not serve (<c>queue+fallback</c>) is outlined by the app in ONE joint
    /// call over all those seeds, or part by part while somebody watches. Null when nothing was served: the caller then outlines
    /// everything in the app.
    /// </summary>
    private async Task<HoldOutlineBatchResult?> MergeAsync(
        byte[] photo,
        (int Width, int Height) size,
        IReadOnlyList<HoldSeed> seeds,
        HoldOutlineBatchOptions options,
        IReadOnlyList<int[]> chunks,
        HoldOutlineBatchResult?[] results,
        bool live,
        CancellationToken ct)
    {
        var left = Enumerable.Range(0, chunks.Count).Where(i => results[i] is null).ToList();
        if (left.Count == chunks.Count)
        {
            return null;
        }

        var outlines = new HoldOutlineResult[seeds.Count];
        for (var i = 0; i < chunks.Count; i++)
        {
            if (results[i] is not { } served)
            {
                continue;
            }

            for (var k = 0; k < chunks[i].Length; k++)
            {
                outlines[chunks[i][k]] = served.Outlines[k];
            }
        }

        if (left.Count > 0)
        {
            IReadOnlyList<int[]> rest = live ? [.. left.Select(i => chunks[i])] : [[.. left.SelectMany(i => chunks[i]).Order()]];
            await caller.InAppAsync(
                RecognitionKinds.OutlineHolds,
                () => LiveOutlines.OutlinePartsAsync(inProcess, photo, seeds, options, rest, outlines, ct));
        }

        return new HoldOutlineBatchResult(size.Width, size.Height, outlines);
    }
}
