// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Recognition;

/// <summary>
/// The recognition worker processes the instance runner has called lately, by claim or heartbeat (in memory, per app process): one
/// claim token per process. A caller splits a big outline batch into as many jobs as there are processes that can outline its
/// holds (<see cref="OutlineProcesses"/>). A process that first called after another one's last call is its successor (a restart):
/// the queue lets only a successor take over the other's job (<see cref="MayTakeOver"/>), and the old token no longer counts.
/// </summary>
public sealed class RecognitionClaimants(TimeProvider? clock = null)
{
    /// <summary>
    /// How long after its last call a process still counts for a split: the longest heartbeat interval (a background claim,
    /// 30 s) plus slack.
    /// </summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(40);

    /// <summary>How long a silent process is remembered: past the longest lease (a background claim, 120 s), so a dead holder is still known as one.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromSeconds(180);

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, ClaimantProcess> processes = new(StringComparer.Ordinal);

    /// <summary>Notes a claim or heartbeat call of <paramref name="runner"/>; only an instance runner process with a claim token counts.</summary>
    public void Seen(GpuRunner runner)
    {
        if (runner.Scope != RunnerScope.Instance || runner.ClaimToken is not { Length: > 0 } token)
        {
            return;
        }

        var now = time.GetUtcNow();
        var outlines = RunnerCapabilities.Has(runner.Capabilities, RecognitionKinds.OutlineHolds);
        processes.AddOrUpdate(
            token,
            _ => new ClaimantProcess(runner.Id, now, now, outlines, runner.Paused is true, runner.MemoryBudgetMb),
            (_, known) => known with { Last = now, Outlines = outlines, Paused = runner.Paused is true, MemoryBudgetMb = runner.MemoryBudgetMb });
    }

    /// <summary>When the process with <paramref name="claimToken"/> first called, or null when it is not known.</summary>
    public DateTimeOffset? FirstCall(string? claimToken) =>
        claimToken is not null && processes.TryGetValue(claimToken, out var known) ? known.First : null;

    /// <summary>Whether a process with <paramref name="claimToken"/> is known (called within <see cref="Retention"/>).</summary>
    public bool Knows(string? claimToken) => claimToken is not null && processes.ContainsKey(claimToken);

    /// <summary>Whether the process with <paramref name="claimToken"/> called at or after <paramref name="since"/>.</summary>
    public bool CalledSince(string? claimToken, DateTimeOffset since) =>
        claimToken is not null && processes.TryGetValue(claimToken, out var known) && known.Last >= since;

    /// <summary>
    /// Whether <paramref name="taker"/> may take over a job of <paramref name="holder"/> that went silent: it is the holder's
    /// successor (first called after the holder's last call), or the holder is not known. Another live process waits for the lease to end.
    /// </summary>
    public bool MayTakeOver(string? taker, string? holder) =>
        holder is null || !processes.TryGetValue(holder, out var old) || (taker is not null && processes.TryGetValue(taker, out var next) && next.First > old.Last);

    /// <summary>
    /// How many distinct processes advertising <c>outline-holds</c> called within <see cref="Window"/>, that are not paused, whose
    /// memory budget fits <paramref name="requiredMemoryMb"/> (null: any) and that no newer process of the same runner replaced.
    /// </summary>
    public int OutlineProcesses(int? requiredMemoryMb = null)
    {
        var now = time.GetUtcNow();
        foreach (var (token, known) in processes)
        {
            if (now - known.Last > Retention)
            {
                processes.TryRemove(new KeyValuePair<string, ClaimantProcess>(token, known));
            }
        }

        var all = processes.Values.ToList();
        return all.Count(p => p.Outlines && !p.Paused && now - p.Last <= Window
                              && (requiredMemoryMb is not { } needed || (p.MemoryBudgetMb ?? 0) >= needed)
                              && !all.Any(n => n.RunnerId == p.RunnerId && n.First > p.Last));
    }
}
