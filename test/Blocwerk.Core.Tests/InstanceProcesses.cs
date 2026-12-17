// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>The instance runner and its worker processes (one row, one claim token each) as the tests play them.</summary>
internal static class InstanceProcesses
{
    /// <summary>An instance-scoped runner row advertising every recognition kind.</summary>
    public static async Task<GpuRunner> RunnerAsync(RecognitionFixture f)
    {
        var runner = await f.RunnerAsync("recognition-pod");
        await using var db = f.Harness.CreateContext();
        await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Scope, RunnerScope.Instance));
        runner.Scope = RunnerScope.Instance;
        return runner;
    }

    /// <summary>The same row as called by the process with <paramref name="claimToken"/>.</summary>
    public static GpuRunner Process(GpuRunner row, string? claimToken) => new()
    {
        Id = row.Id,
        Name = row.Name,
        KeyHash = row.KeyHash,
        KeyPrefix = row.KeyPrefix,
        Scope = row.Scope,
        Capabilities = row.Capabilities,
        MemoryBudgetMb = row.MemoryBudgetMb,
        ClaimToken = claimToken,
    };
}
