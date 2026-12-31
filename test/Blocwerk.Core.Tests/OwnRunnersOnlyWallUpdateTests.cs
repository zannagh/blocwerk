// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Tests.Refresh;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>A wall with holds and the switch is not updated from new photos: old holds could not be matched.</summary>
public class OwnRunnersOnlyWallUpdateTests
{
    [Fact]
    public async Task ARefresh_IsRefusedAtItsStart_UnlessTheWallStartsOver()
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        await s.SeedWallAsync();
        await OwnOnlySwitch.SetAsync(h, h.WallId);
        var id = await s.DropPhotosAsync(1);
        await s.Service.SortAsync(id);
        await s.RunQueuedAsync();
        var sorted = await s.CurrentAsync();
        var picks = sorted.Picks.Select(p => new PanelChoice(p.Col, p.Row, (Guid?)null)).ToList();

        var refused = await Assert.ThrowsAsync<OwnRunnersOnlyException>(() => s.Service.StartAsync(id, picks));

        Assert.Equal(OwnRunnersOnlyException.NoWallUpdate, refused.Message);
    }

    [Fact]
    public async Task AnUpdateStagedBeforeTheSwitch_IsNotCarriedBlind()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        WallUpdateSessionFixture.NoDetections(h);
        var service = WallUpdateSessionFixture.BigUpdate(h);
        await service.StageAsync(h.WallId, WallUpdateSessionFixture.CentrePhoto());
        await OwnOnlySwitch.SetAsync(h, h.WallId);

        await Assert.ThrowsAsync<OwnRunnersOnlyException>(() => service.ResumeAsync(h.WallId));
    }

    [Fact]
    public async Task HoldsThatAreOnlyStagedOrHistoric_DoNotBlockAFirstSetup()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await using (var db = h.CreateContext())
        {
            await db.Holds.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(x => x.Generation, x => x.Generation + 1).SetProperty(x => x.WallPanelId, (Guid?)null));
        }

        await OwnOnlySwitch.SetAsync(h, h.WallId);

        await using var check = h.CreateContext();
        await OwnRunnersOnlyWalls.EnsureMayUpdateAsync(check, h.WallId);
    }
}
