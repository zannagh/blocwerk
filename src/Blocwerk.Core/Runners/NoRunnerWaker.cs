// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>No waking on this server: jobs wait until a runner comes online by itself.</summary>
public sealed class NoRunnerWaker : IRunnerWaker
{
    /// <inheritdoc />
    public bool Wakes(Entities.GpuJobKind kind) => false;

    /// <inheritdoc />
    public Task<RunnerWakeStatus> StatusAsync(CancellationToken ct) => Task.FromResult(RunnerWakeStatus.Off);

    /// <inheritdoc />
    public Task WakeAsync(int jobs, string reason, CancellationToken ct) => Task.CompletedTask;

    /// <inheritdoc />
    public Task SweepAsync(RunnerWakeFacts facts, CancellationToken ct) => Task.CompletedTask;
}
