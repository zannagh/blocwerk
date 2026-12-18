// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Web.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The shared set of public walls the read limit asks: it loses a wall made private at its next refresh, and its refresh
/// belongs to nobody's request (its own five-second timeout), so a caller that gives up cannot cancel it and leave it
/// stale.
/// </summary>
public sealed class PublicWallSetTests
{
    [Fact]
    public async Task TheSetOfPublicWalls_LosesAWallMadePrivate_AtTheNextRefresh()
    {
        using var f = await FixtureAsync();
        var set = new PublicWallSet(TimeSpan.Zero);
        var reads = new Blocwerk.Core.Data.PublicOnlyDbContextFactory(f.Harness.RootContextFactory, PublicWallsSwitch.On);

        Assert.Equal(true, await set.ContainsAsync(reads, f.WallId));
        Assert.Equal(false, await set.ContainsAsync(reads, f.OtherWallId));
        await using (var db = f.Harness.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == f.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsPublic, false));
        }

        Assert.Equal(false, await set.ContainsAsync(reads, f.WallId));
        Assert.Equal(TimeSpan.FromSeconds(5), PublicWallSet.DefaultRefresh);
    }

    [Fact]
    public async Task TheSharedRefresh_TakesNoCallersToken_AndIsKeptForItsInterval()
    {
        using var f = await FixtureAsync();
        var set = new PublicWallSet(TimeSpan.FromHours(1));
        var reads = new Blocwerk.Core.Data.PublicOnlyDbContextFactory(f.Harness.RootContextFactory, PublicWallsSwitch.On);

        // No caller's token reaches the refresh (an aborted request cannot cancel it): it fills the set once and the set
        // is kept for its interval, whatever changes meanwhile.
        Assert.DoesNotContain(
            typeof(PublicWallSet).GetMethod(nameof(PublicWallSet.ContainsAsync))!.GetParameters(),
            p => p.ParameterType == typeof(CancellationToken));
        Assert.Equal(true, await set.ContainsAsync(reads, f.WallId));
        await using (var db = f.Harness.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == f.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsPublic, false));
        }

        Assert.Equal(true, await set.ContainsAsync(reads, f.WallId));
    }

    [Fact]
    public async Task UntilARefreshSucceeds_NoWallIsKnown_AndAStrangerOnOneIsCounted()
    {
        var set = new PublicWallSet(TimeSpan.Zero);
        var unusable = new Blocwerk.Core.Data.PublicOnlyDbContextFactory(new ThrowingRootDbContextFactory(), PublicWallsSwitch.On);

        Assert.Null(await set.ContainsAsync(unusable, Guid.NewGuid()));
    }

    // A public wall and the fixture's private one.
    private static async Task<DataDocumentFixture> FixtureAsync()
    {
        var f = new DataDocumentFixture();
        await f.SeedAsync();
        await using var db = f.Harness.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == f.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsPublic, true));
        return f;
    }
}
