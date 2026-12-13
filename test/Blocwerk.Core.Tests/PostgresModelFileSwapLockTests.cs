// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Compute;
using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A swap of a model's texture set or photo-real view decides which old files no row names and deletes them; a demo copy
/// of the wall copies those rows (same files). Both hold the wall's row (PostgreSQL, READ COMMITTED), so the swap waits
/// for a copy that has read the old rows until it has committed its own.
/// </summary>
[Trait("Db", "Postgres")]
public class PostgresModelFileSwapLockTests
{
    [PostgresFact]
    public async Task ATextureSwap_WaitsForItsWall()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        using var s = new CaptureScenario(h);
        s.Client.Terminal["textures"] = new ComputeJobStatus { Status = ComputeJobStates.Failed, Error = "no coverage" };
        var captureId = await s.StartCaptureAsync();
        Assert.Equal(captureId, await s.Queue.DequeueAsync(CancellationToken.None));
        await s.Processor.ProcessAsync(captureId, CancellationToken.None);
        s.Client.Terminal.Remove("textures");
        Assert.Empty(await s.Service.RerenderTexturesAsync(captureId));
        Assert.Equal(captureId, await s.TextureQueue.DequeueAsync(CancellationToken.None));

        await PostgresWallLockAssert.WaitsForTheWallAsync(
            h, h.WallId, () => s.Processor.RerenderTexturesAsync(captureId, CancellationToken.None));
    }

    [PostgresFact]
    public async Task AViewSwap_WaitsForItsWall()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        using var f = await RunnerCaptureFlow.StartAsync(h);
        Assert.Equal(RunnerJobOutcome.Ok, await f.PreviewAsync(7000));

        await PostgresWallLockAssert.WaitsForTheWallAsync(h, h.WallId, f.InstallPreviewAsync);
    }
}
