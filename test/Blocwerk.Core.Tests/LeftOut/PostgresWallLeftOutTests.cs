// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Scan.Processing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.LeftOut;

/// <summary>Adding a piece and starting a scan at the same moment, on a real PostgreSQL with its row locks.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresWallLeftOutTests
{
    [PostgresFact]
    public async Task TheAddIsFirst_TheStartWaits_AndIsRefused()
    {
        var database = PostgresTestDatabase.Create();
        using var h = new WallTestHarness(database);
        var (s, p, scanId) = await SeedAsync(h);
        using var owned = p;
        var pause = new PauseBeforeSave(database.ConnectionString);
        var adding = new WallGeometryCorrectionService(pause, h.CurrentUser, s.Queue, NullLogger<WallGeometryCorrectionService>.Instance);

        var add = Task.Run(() => adding.AddAsync(h.WallId, "u0", s.ModelId));
        await pause.Reached.WaitAsync(TimeSpan.FromSeconds(60));
        var start = Task.Run(() => p.Service.StartAsync(h.WallId, scanId, null, CancellationToken.None));
        await PostgresLockWait.UntilAsync(database.ConnectionString, start);
        Assert.False(start.IsCompleted);
        pause.Release();

        Assert.Equal("Surface 2", await add.WaitAsync(TimeSpan.FromSeconds(60)));
        await Assert.ThrowsAsync<ScanUploadException>(() => start.WaitAsync(TimeSpan.FromSeconds(60)));
    }

    [PostgresFact]
    public async Task TheStartIsFirst_TheAddWaits_AndIsRefused()
    {
        var database = PostgresTestDatabase.Create();
        using var h = new WallTestHarness(database);
        var (s, p, scanId) = await SeedAsync(h);
        using var owned = p;
        var pause = new PauseBeforeSave(database.ConnectionString);
        var starting = new WallScanProcessService(pause, h.CurrentUser, p.Scans.Files, p.Queue, NullLogger<WallScanProcessService>.Instance);

        var start = Task.Run(() => starting.StartAsync(h.WallId, scanId, null, CancellationToken.None));
        await pause.Reached.WaitAsync(TimeSpan.FromSeconds(60));
        var add = Task.Run(() => s.AddAsync(h));
        await PostgresLockWait.UntilAsync(database.ConnectionString, add);
        Assert.False(add.IsCompleted);
        pause.Release();

        await start.WaitAsync(TimeSpan.FromSeconds(60));
        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => add.WaitAsync(TimeSpan.FromSeconds(60)));
        Assert.Equal(LeftOutWords.Sentence(LeftOutBlock.Processing), refusal.Message);
    }

    private static async Task<(LeftOutScenario Wall, ScanProcessScenario Scan, Guid ScanId)> SeedAsync(WallTestHarness h)
    {
        var s = await LeftOutScenario.SeedAsync(h);
        await LeftOutScenario.AddPlaceableHoldsAsync(h);
        var p = new ScanProcessScenario(h);
        return (s, p, await p.ReceivePhotoScanAsync(withModel: false, seed: false));
    }
}
