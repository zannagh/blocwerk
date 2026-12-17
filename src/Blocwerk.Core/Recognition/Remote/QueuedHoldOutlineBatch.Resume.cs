// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Recognition.Remote;

/// <summary>
/// A background batch found again after a restart: its chunk jobs that have not ended are taken up as they were cut, whatever
/// number of worker processes is seen now; jobs of no plan this batch could have made are cancelled, so none is left orphaned.
/// </summary>
public sealed partial class QueuedHoldOutlineBatch
{
    private async Task<IReadOnlyList<int[]>> ResumePlanAsync(
        string callerKey,
        byte[] photo,
        (int Width, int Height) size,
        IReadOnlyList<HoldSeed> seeds,
        HoldOutlineBatchOptions options,
        IReadOnlyList<int[]> planned,
        CancellationToken ct)
    {
        var live = await caller.LiveJobsAsync($"{callerKey}:", ct);
        if (live.Count == 0)
        {
            return planned;
        }

        // Follow-up: when several plans fit, the one covering the most live jobs should win; the first that covers them all does.
        var liveKeys = live.Select(j => j.CallerKey).ToHashSet(StringComparer.Ordinal);
        var plans = new List<IReadOnlyList<int[]>> { planned, new[] { Enumerable.Range(0, seeds.Count).ToArray() } };
        plans.AddRange(Enumerable.Range(2, caller.Options.OutlineMaxChunks - 1).Select(k => OutlineChunker.Split(seeds, size.Width, size.Height, k)));
        foreach (var plan in plans)
        {
            var keys = plan.Select(chunk => $"{callerKey}:{Hash(photo, RequestOf(chunk.Select(i => seeds[i]).ToList(), options))}").ToHashSet(StringComparer.Ordinal);
            if (liveKeys.IsSubsetOf(keys))
            {
                return plan;
            }
        }

        foreach (var job in live)
        {
            await caller.CancelAsync(job.Id, "a restarted batch outlines these seeds differently");
        }

        return planned;
    }
}
