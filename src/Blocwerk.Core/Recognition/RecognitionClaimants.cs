// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Recognition;

/// <summary>
/// The recognition worker processes the instance runner has called lately, by claim or heartbeat (in memory, per app process): one
/// claim token per process. A caller splits a big outline batch into as many jobs as there are processes that outline holds
/// (<see cref="OutlineProcesses"/>).
/// </summary>
public sealed class RecognitionClaimants(TimeProvider? clock = null)
{
    /// <summary>
    /// How long after its last call a process still counts, and how long a new process counts as new: the longest heartbeat
    /// interval (a background claim, 30 s) plus slack. A dead process stops counting for the split within this.
    /// </summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(40);

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, DateTimeOffset> outliners = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> calls = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> firstCalls = new(StringComparer.Ordinal);

    /// <summary>
    /// Notes a claim or heartbeat call of <paramref name="runner"/>; only an instance runner process with a claim token counts,
    /// and for <see cref="OutlineProcesses"/> only one that advertises outlining.
    /// </summary>
    public void Seen(GpuRunner runner)
    {
        if (runner.Scope != RunnerScope.Instance || runner.ClaimToken is not { Length: > 0 } token)
        {
            return;
        }

        var now = time.GetUtcNow();
        calls[token] = now;
        firstCalls.TryAdd(token, now);
        if (RunnerCapabilities.Has(runner.Capabilities, RecognitionKinds.OutlineHolds))
        {
            outliners[token] = now;
        }
    }

    /// <summary>When the process with <paramref name="claimToken"/> first called, if that is within <see cref="Window"/> (a new process); else null.</summary>
    public DateTimeOffset? NewSince(string? claimToken) =>
        claimToken is not null && firstCalls.TryGetValue(claimToken, out var first) && time.GetUtcNow() - first <= Window ? first : null;

    /// <summary>Whether the process with <paramref name="claimToken"/> called at or after <paramref name="since"/>.</summary>
    public bool CalledSince(string? claimToken, DateTimeOffset since) =>
        claimToken is not null && calls.TryGetValue(claimToken, out var at) && at >= since;

    /// <summary>How many distinct processes advertising <c>outline-holds</c> claimed within <see cref="Window"/>.</summary>
    public int OutlineProcesses()
    {
        var since = time.GetUtcNow() - Window;
        foreach (var (token, at) in outliners)
        {
            if (at < since)
            {
                outliners.TryRemove(token, out _);
            }
        }

        foreach (var (token, at) in calls)
        {
            if (at < since - Window)
            {
                calls.TryRemove(token, out _);
                firstCalls.TryRemove(token, out _);
            }
        }

        return outliners.Count;
    }
}
