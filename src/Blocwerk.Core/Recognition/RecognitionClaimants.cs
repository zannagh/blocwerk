// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Recognition;

/// <summary>
/// The recognition worker processes the instance runner has claimed from lately (in memory, per app process): one claim token
/// per process. A caller splits a big outline batch into as many jobs as there are processes that outline holds
/// (<see cref="OutlineProcesses"/>).
/// </summary>
public sealed class RecognitionClaimants(TimeProvider? clock = null)
{
    /// <summary>How long after its last claim call a process still counts (a claim long-poll re-asks every few seconds).</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, DateTimeOffset> outliners = new(StringComparer.Ordinal);

    /// <summary>Notes a claim call of <paramref name="runner"/>; only an instance runner process with a claim token that advertises outlining counts.</summary>
    public void Seen(GpuRunner runner)
    {
        if (runner.Scope == RunnerScope.Instance && runner.ClaimToken is { Length: > 0 } token
            && RunnerCapabilities.Has(runner.Capabilities, RecognitionKinds.OutlineHolds))
        {
            outliners[token] = time.GetUtcNow();
        }
    }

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

        return outliners.Count;
    }
}
