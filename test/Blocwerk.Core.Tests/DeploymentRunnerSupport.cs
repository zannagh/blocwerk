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
        await new InstanceRunnerRegistration(f.Harness.RootContextFactory, recognition, NullLogger<InstanceRunnerRegistration>.Instance)
            .ApplyAsync(CancellationToken.None);
        return await RowAsync(f, RunnerScope.Instance);
    }

    /// <summary>The row of <paramref name="scope"/>, or null.</summary>
    public static async Task<GpuRunner?> RowAsync(RunnerFixture f, RunnerScope scope)
    {
        await using var db = f.Harness.CreateContext();
        return await db.GpuRunners.AsNoTracking().SingleOrDefaultAsync(r => r.Scope == scope);
    }
}
