// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>Helpers for the deployment runner tests: its options, its start-up registration and its row.</summary>
internal static class DeploymentRunnerSupport
{
    /// <summary>The deployment runner's key in these tests (only its hash reaches the options).</summary>
    public const string Key = "deployment-key-for-tests-0123456789abcdefghij";

    /// <summary>Options of an enabled deployment runner with <paramref name="key"/> (default: <see cref="Key"/>).</summary>
    public static DeploymentRunnerOptions Enabled(string key = Key) => new() { Enabled = true, KeyHash = GpuRunnerTokens.Hash(key) };

    /// <summary>Recognition options with the instance key <paramref name="instanceKey"/>, or none.</summary>
    public static RecognitionQueueOptions RecognitionOptions(string? instanceKey = null) =>
        new() { InstanceKeyHash = instanceKey is null ? null : GpuRunnerTokens.Hash(instanceKey) };

    /// <summary>Runs the start-up registration of the deployment runner; returns its row (or null).</summary>
    public static async Task<GpuRunner?> RegisterAsync(RunnerFixture f, DeploymentRunnerOptions options, RecognitionQueueOptions? recognition = null)
    {
        await new DeploymentRunnerRegistration(
                f.Harness.RootContextFactory, options, recognition ?? RecognitionOptions(), f.Queue, NullLogger<DeploymentRunnerRegistration>.Instance)
            .ApplyAsync(CancellationToken.None);
        return await RowAsync(f, RunnerScope.Deployment);
    }

    /// <summary>Runs the start-up registration of the instance runner; returns its row (or null).</summary>
    public static async Task<GpuRunner?> RegisterInstanceAsync(RunnerFixture f, RecognitionQueueOptions recognition)
    {
        await new InstanceRunnerRegistration(
                f.Harness.RootContextFactory, recognition, f.Queue, NullLogger<InstanceRunnerRegistration>.Instance)
            .ApplyAsync(CancellationToken.None);
        return await RowAsync(f, RunnerScope.Instance);
    }

    /// <summary>A queued job that <paramref name="runnerId"/> now holds (running, lease ahead).</summary>
    public static async Task<GpuJob> HeldJobAsync(RunnerFixture f, Guid runnerId)
    {
        var job = await f.AddJobAsync(f.Harness.WallId);
        await using var db = f.Harness.CreateContext();
        await db.GpuJobs.Where(j => j.Id == job.Id).ExecuteUpdateAsync(s => s
            .SetProperty(j => j.Status, GpuJobStatus.Running)
            .SetProperty(j => j.ClaimedByRunnerId, runnerId)
            .SetProperty(j => j.LeaseExpiresAt, f.Clock.GetUtcNow().AddMinutes(5)));
        return job;
    }

    /// <summary>The job, read back.</summary>
    public static async Task<GpuJob> JobAsync(RunnerFixture f, Guid jobId)
    {
        await using var db = f.Harness.CreateContext();
        return await db.GpuJobs.AsNoTracking().SingleAsync(j => j.Id == jobId);
    }

    /// <summary>Registers the deployment runner, online now (or seen <paramref name="ago"/>) with <paramref name="capabilities"/>.</summary>
    public static async Task<GpuRunner> OnlineAsync(RunnerFixture f, string capabilities = "splat", TimeSpan? ago = null)
    {
        var runner = (await RegisterAsync(f, Enabled()))!;
        var seen = f.Clock.GetUtcNow() - (ago ?? TimeSpan.Zero);
        await using var db = f.Harness.CreateContext();
        await db.GpuRunners.Where(r => r.Id == runner.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Capabilities, capabilities).SetProperty(r => r.LastSeenAt, seen));
        runner.Capabilities = capabilities;
        runner.LastSeenAt = seen;
        return runner;
    }

    /// <summary>The wall's admins opt <paramref name="wallId"/> out of the deployment runner.</summary>
    public static async Task OptOutAsync(RunnerFixture f, Guid wallId)
    {
        await using var db = f.Harness.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.DeploymentRunnerOptOut, true));
    }

    /// <summary>Registers the deployment or the instance runner, online now, for the recognition kinds in <paramref name="capabilities"/> (default: all).</summary>
    public static async Task<GpuRunner> RecognitionRunnerAsync(RecognitionFixture f, RunnerScope scope, string? capabilities = null)
    {
        var runner = scope == RunnerScope.Instance
            ? (await RegisterInstanceAsync(f.Runners, RecognitionOptions("instance-key-for-tests-0123456789abcdefghijk")))!
            : (await RegisterAsync(f.Runners, Enabled()))!;
        runner.Capabilities = capabilities ?? string.Join(',', RecognitionKinds.All);
        runner.MemoryBudgetMb = 2048;
        runner.LastSeenAt = f.Clock.GetUtcNow();
        await using var db = f.Harness.CreateContext();
        await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s
            .SetProperty(r => r.Capabilities, runner.Capabilities)
            .SetProperty(r => r.MemoryBudgetMb, runner.MemoryBudgetMb)
            .SetProperty(r => r.LastSeenAt, runner.LastSeenAt));
        return runner;
    }

    /// <summary>Pauses <paramref name="runner"/> (as its hello would).</summary>
    public static async Task PauseAsync(RunnerFixture f, GpuRunner runner)
    {
        await using var db = f.Harness.CreateContext();
        await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Paused, true));
    }

    /// <summary>The row of <paramref name="scope"/>, or null.</summary>
    public static async Task<GpuRunner?> RowAsync(RunnerFixture f, RunnerScope scope)
    {
        await using var db = f.Harness.CreateContext();
        return await db.GpuRunners.AsNoTracking().SingleOrDefaultAsync(r => r.Scope == scope);
    }
}
