// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>
/// Wakes the installation's scan computer when a job of a waking kind waits and no runner that may take it is online, and
/// releases it once a wake this server made brought it up and it has had nothing to do for a while. One wake for the
/// installation, not per job: a wake in progress or a cool-down makes further asks do nothing. Asked from the sweep, like
/// <see cref="IOnDemandComputeLauncher"/>. The default (<see cref="NoRunnerWaker"/>) wakes nothing: jobs wait as before.
/// </summary>
public interface IRunnerWaker
{
    /// <summary>Whether a queued job of <paramref name="kind"/> may wake the scan computer.</summary>
    bool Wakes(Entities.GpuJobKind kind);

    /// <summary>Where the wake stands now.</summary>
    Task<RunnerWakeStatus> StatusAsync(CancellationToken ct);

    /// <summary>Asks for a wake for <paramref name="jobs"/> waiting jobs of <paramref name="reason"/> (a kind's wire name).</summary>
    Task WakeAsync(int jobs, string reason, CancellationToken ct);

    /// <summary>Once per sweep: retries a pending call, ends a wake no runner answered, and releases an idle woken runner.</summary>
    Task SweepAsync(RunnerWakeFacts facts, CancellationToken ct);
}
