// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>A boulder saved at the very moment the wall is started again, on a real PostgreSQL with its row locks.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresScanStartAgainTests
{
    [PostgresFact]
    public async Task TheBoulderIsFirst_StartingAgainWaits_SeesIt_AndDeletesNothing()
    {
        var database = PostgresTestDatabase.Create();
        using var h = new WallTestHarness(database);
        using var s = await ScanStartAgainTests.AppliedAsync(h);
        var hold = (await s.LiveHoldsAsync())[0].Id;
        var pause = new PauseBeforeSave(database.ConnectionString);
        var boulders = new BoulderService(pause, h.CurrentUser, h.ActivityLog, NullLogger<BoulderService>.Instance, clipStorage: h.BetaStorage);

        var save = Task.Run(() => boulders.CreateBoulderAsync(s.WallId, "First", null, [new(hold)]));
        await pause.Reached.WaitAsync(TimeSpan.FromSeconds(60));
        var again = Task.Run(() => s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None));
        await PostgresLockWait.UntilAsync(database.ConnectionString, again);
        Assert.False(again.IsCompleted);
        pause.Release();

        var boulder = await save.WaitAsync(TimeSpan.FromSeconds(60));
        var ex = await Assert.ThrowsAsync<ScanUploadException>(() => again.WaitAsync(TimeSpan.FromSeconds(60)));
        Assert.Equal(StartAgainStops.Boulder, ex.Message);
        Assert.Equal((22, 1), ((await s.LiveHoldsAsync()).Count, (await s.WallAsync()).CurrentGeneration));
        await using var db = h.CreateContext();
        Assert.Equal([hold], await db.BoulderHolds.Where(x => x.BoulderId == boulder.Id).Select(x => x.HoldId).ToListAsync());
    }

    [PostgresFact]
    public async Task StartingAgainIsFirst_TheBoulderWaits_AndIsRefused()
    {
        var database = PostgresTestDatabase.Create();
        using var h = new WallTestHarness(database);
        using var s = await ScanStartAgainTests.AppliedAsync(h);
        var hold = (await s.LiveHoldsAsync())[0].Id;
        var pause = new PauseBeforeSave(database.ConnectionString);
        var service = new WallScanProcessService(pause, h.CurrentUser, s.Scan.Files, s.Scan.Queue, NullLogger<WallScanProcessService>.Instance);

        var again = Task.Run(() => service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None));
        await pause.Reached.WaitAsync(TimeSpan.FromSeconds(60));
        var save = Task.Run(() => h.BoulderService.CreateBoulderAsync(s.WallId, "Late", null, [new(hold)]));
        await PostgresLockWait.UntilAsync(database.ConnectionString, save);
        Assert.False(save.IsCompleted);
        pause.Release();

        await again.WaitAsync(TimeSpan.FromSeconds(60));
        await Assert.ThrowsAnyAsync<UserFacingException>(() => save.WaitAsync(TimeSpan.FromSeconds(60)));
        await ScanStartAgainTests.AssertEmptyAsync(h, s);
        await using var db = h.CreateContext();
        Assert.False(await db.Boulders.IgnoreQueryFilters().AnyAsync(b => b.WallId == s.WallId));
    }
}
