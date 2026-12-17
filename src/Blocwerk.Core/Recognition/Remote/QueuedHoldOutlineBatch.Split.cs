// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Recognition.Remote;

/// <summary>
/// The split of a big batch over several recognition processes: every chunk is its own job, run at the same time, and the
/// outlines are merged back in the seed order of the call.
/// </summary>
public sealed partial class QueuedHoldOutlineBatch
{
    private async Task<HoldOutlineBatchResult?> RunSplitAsync(
        RecognitionLane lane,
        string? callerKey,
        byte[] photo,
        (int Width, int Height) size,
        IReadOnlyList<HoldSeed> seeds,
        HoldOutlineBatchOptions options,
        IReadOnlyList<int[]> chunks,
        CancellationToken ct)
    {
        logger?.LogInformation(
            "Outlining {Seeds} seeds as {Chunks} jobs for {Processes} recognition processes", seeds.Count, chunks.Count, claimants?.OutlineProcesses() ?? 0);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var jobs = new ConcurrentDictionary<int, Guid>();
        var tasks = new Task<HoldOutlineBatchResult?>[chunks.Count];
        var earlier = TimeSpan.Zero;
        for (var i = 0; i < chunks.Count; i++)
        {
            var index = i;
            var part = chunks[i].Select(x => seeds[x]).ToList();

            // One worker takes the chunks in turn, so chunk i may wait for the run budgets of the chunks before it.
            TimeSpan? claimWait = lane == RecognitionLane.Interactive && i > 0 ? caller.Options.InteractiveClaimWait + earlier : null;
            tasks[i] = RunChunkAsync(lane, callerKey, photo, size.Width, size.Height, part, options, claimWait, id => jobs[index] = id, stop.Token);
            earlier += caller.Options.RunOf(RecognitionKinds.OutlineHolds, RecognitionLane.Interactive, 0, part.Count);
        }

        var results = await AwaitChunksAsync(tasks, jobs, stop, ct);
        return await MergeAsync(photo, size, seeds, options, chunks, results, ct);
    }

    /// <summary>
    /// Waits for every chunk. The first failure (a strict queue's "unavailable") cancels the rest and is rethrown once they ended;
    /// the first chunk the queue did not serve cancels the siblings no runner claimed yet, so they do not wait out their claim wait.
    /// </summary>
    private async Task<HoldOutlineBatchResult?[]> AwaitChunksAsync(
        Task<HoldOutlineBatchResult?>[] tasks, ConcurrentDictionary<int, Guid> jobs, CancellationTokenSource stop, CancellationToken ct)
    {
        var results = new HoldOutlineBatchResult?[tasks.Length];
        var open = Enumerable.Range(0, tasks.Length).ToList();
        Exception? failure = null;
        var unservedSeen = false;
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

            if (results[chunk] is null && !unservedSeen)
            {
                unservedSeen = true;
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

    private async Task CancelUnclaimedAsync(List<int> open, ConcurrentDictionary<int, Guid> jobs)
    {
        foreach (var chunk in open)
        {
            if (jobs.TryGetValue(chunk, out var id))
            {
                await caller.CancelQueuedAsync(id, "a sibling outline job was not served; the app outlines the rest");
            }
        }
    }

    /// <summary>
    /// The served chunks in seed order; what the queue did not serve (<c>queue+fallback</c>) is outlined by the app in ONE joint
    /// call over all those seeds. Null when nothing was served: the caller then outlines everything in the app.
    /// </summary>
    private async Task<HoldOutlineBatchResult?> MergeAsync(
        byte[] photo,
        (int Width, int Height) size,
        IReadOnlyList<HoldSeed> seeds,
        HoldOutlineBatchOptions options,
        IReadOnlyList<int[]> chunks,
        HoldOutlineBatchResult?[] results,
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
            for (var k = 0; results[i] is { } served && k < chunks[i].Length; k++)
            {
                outlines[chunks[i][k]] = served.Outlines[k];
            }
        }

        if (left.Count > 0)
        {
            var rest = left.SelectMany(i => chunks[i]).Order().ToArray();
            var inApp = await inProcess.OutlineAsync(photo, rest.Select(x => seeds[x]).ToList(), options, ct);
            for (var k = 0; k < rest.Length; k++)
            {
                outlines[rest[k]] = inApp.Outlines[k];
            }
        }

        return new HoldOutlineBatchResult(size.Width, size.Height, outlines);
    }
}
