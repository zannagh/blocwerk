// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Redetect;
using Blocwerk.Web.State;

namespace Blocwerk.Core.Tests;

/// <summary>A planner whose runs wait until the test finishes them, recording each run's token.</summary>
internal sealed class ControlledRedetectPlanner : IRedetectPlanner
{
    private readonly ConcurrentQueue<(TaskCompletionSource<PanelRedetectPlan> Run, CancellationToken Token)> runs = new();
    private readonly SemaphoreSlim started = new(0);

    /// <summary>The runs started so far, oldest first.</summary>
    public IReadOnlyList<(TaskCompletionSource<PanelRedetectPlan> Run, CancellationToken Token)> Runs => [.. runs];

    /// <inheritdoc/>
    public Task<PanelRedetectPlan> PlanAsync(User user, Guid wallId, Guid panelId, CancellationToken ct)
    {
        var run = new TaskCompletionSource<PanelRedetectPlan>(TaskCreationOptions.RunContinuationsAsynchronously);
        runs.Enqueue((run, ct));
        started.Release();
        return run.Task;
    }

    /// <summary>Waits until <paramref name="count"/> more runs have started.</summary>
    public async Task WaitForRunsAsync(int count = 1)
    {
        for (var i = 0; i < count; i++)
        {
            Assert.True(await started.WaitAsync(TimeSpan.FromSeconds(10)), "the planner was not called");
        }
    }

    /// <summary>A plan with nothing in it, for <paramref name="wallId"/> and <paramref name="panelId"/>.</summary>
    public static PanelRedetectPlan Empty(Guid wallId, Guid panelId) =>
        new(wallId, panelId, [], new PanelRedetectSummary(0, 0, 0, 0, [], 0, 0, 0, 0));
}
