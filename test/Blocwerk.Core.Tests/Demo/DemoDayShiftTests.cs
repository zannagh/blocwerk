// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Demo;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// One day shift per source wall: drawn at its first copy, stored on it, and used by every later copy and refresh, so
/// lining up several copies tells nothing about the real days.
/// </summary>
public sealed class DemoDayShiftTests
{
    [Fact]
    public async Task TheFirstCopy_StoresTheShift_OnTheSourceWall()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);

        var result = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        var stored = (await db.Walls.SingleAsync(w => w.Id == h.WallId)).DemoDayShift;
        Assert.InRange(stored!.Value, DemoDates.MinShiftDays, DemoDates.MaxShiftDays);
        Assert.Equal(stored.Value, await ShiftAsync(h, s, result.WallId));
    }

    [Fact]
    public async Task EveryCopyAndRefresh_UsesTheStoredShift()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);
        await using (var seed = h.CreateContext())
        {
            (await seed.Walls.SingleAsync(w => w.Id == h.WallId)).DemoDayShift = 4;
            await seed.SaveChangesAsync();
        }

        var first = await DemoSourceScenario.CopyAsync(h);
        var second = await DemoSourceScenario.CopyAsync(h);
        await DemoSourceScenario.RefreshAsync(h, first.WallId);
        await DemoSourceScenario.RefreshAsync(h, first.WallId);

        Assert.Equal(4, await ShiftAsync(h, s, first.WallId));
        Assert.Equal(4, await ShiftAsync(h, s, second.WallId));
        await using var db = h.CreateContext();
        Assert.Equal(4, (await db.Walls.SingleAsync(w => w.Id == h.WallId)).DemoDayShift);
    }

    [Fact]
    public async Task ManyCopies_AllShowTheSameDays()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);
        var demo = await DemoSourceScenario.CopyAsync(h);

        var shifts = new List<int> { await ShiftAsync(h, s, demo.WallId) };
        for (var i = 0; i < 6; i++)
        {
            await DemoSourceScenario.RefreshAsync(h, demo.WallId);
            shifts.Add(await ShiftAsync(h, s, demo.WallId));
        }

        Assert.Single(shifts.Distinct());
    }

    /// <summary>How many days the demo's copy of the main boulder moved its publish day back.</summary>
    private static async Task<int> ShiftAsync(WallTestHarness h, DemoSourceScenario s, Guid demoId)
    {
        await using var db = h.CreateContext();
        var source = await db.Boulders.SingleAsync(b => b.Id == s.Published);
        var copy = await db.Boulders.SingleAsync(b => b.WallId == demoId && b.Name == "Crimp line");
        return (source.PublishedAt!.Value.UtcDateTime.Date - copy.PublishedAt!.Value.UtcDateTime).Days;
    }
}
