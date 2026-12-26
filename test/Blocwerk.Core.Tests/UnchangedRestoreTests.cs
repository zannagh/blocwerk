// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>"Mark unchanged" brings back the boulders a moved hold retired, never one that has lost a hold.</summary>
public sealed class UnchangedRestoreTests
{
    [Fact]
    public async Task ABoulderRetiredByADeletedHold_StaysHistoric()
    {
        using var h = new WallTestHarness();
        var (boulder, kept, other) = await SeedAsync(h);
        await h.WallService.DeleteHoldAsync(other);
        Assert.True(await IsHistoricAsync(h, boulder));

        var restored = await h.WallService.RestoreBouldersForUnchangedHoldAsync(kept);

        Assert.Equal((0, true), (restored, await IsHistoricAsync(h, boulder)));
    }

    [Fact]
    public async Task ABoulderRetiredByAMovedHold_ComesBack()
    {
        using var h = new WallTestHarness();
        var (boulder, kept, _) = await SeedAsync(h);
        await h.WallService.UpdateHoldAsync(kept, new HoldEdit { X = 0.5, Y = 0.5, Radius = 0.02 });
        Assert.True(await IsHistoricAsync(h, boulder));

        var restored = await h.WallService.RestoreBouldersForUnchangedHoldAsync(kept);

        Assert.Equal((1, false), (restored, await IsHistoricAsync(h, boulder)));
    }

    [Fact]
    public async Task ABoulderRetiredByAMovedHold_ThatThenLosesAnother_StaysHistoric()
    {
        using var h = new WallTestHarness();
        var (boulder, kept, other) = await SeedAsync(h);
        await h.WallService.UpdateHoldAsync(kept, new HoldEdit { X = 0.5, Y = 0.5, Radius = 0.02 });
        await h.WallService.DeleteHoldAsync(other);

        Assert.Equal(0, await h.WallService.RestoreBouldersForUnchangedHoldAsync(kept));
        Assert.True(await IsHistoricAsync(h, boulder));
    }

    [Fact]
    public async Task ABoulderRevisedAfterItLostAHold_IsWholeAgain()
    {
        using var h = new WallTestHarness();
        var (boulder, kept, other) = await SeedAsync(h);
        await h.WallService.DeleteHoldAsync(other);
        await h.BoulderService.ReviseBoulderAsync(boulder, [new BoulderHoldInput(kept, HoldType.Normal, HoldUsage.HandAndFoot)]);
        await h.WallService.UpdateHoldAsync(kept, new HoldEdit { X = 0.5, Y = 0.5, Radius = 0.02 });
        Assert.True(await IsHistoricAsync(h, boulder));

        Assert.Equal(1, await h.WallService.RestoreBouldersForUnchangedHoldAsync(kept));
        Assert.False(await IsHistoricAsync(h, boulder));
    }

    /// <summary>The hold is still stored, but its photo was replaced by a newer one: it is not on the wall any more.</summary>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task ABoulderWithAHoldOfAReplacedPhoto_StaysHistoric(bool replaced, int expected)
    {
        using var h = new WallTestHarness();
        var (boulder, kept, other) = await SeedAsync(h);
        await using (var db = h.CreateContext())
        {
            WallPanel Photo(int col, int generation) =>
                new() { WallId = h.WallId, Col = col, Generation = generation, Photo = [1], PhotoContentType = "image/jpeg" };
            var (centre, side) = (Photo(0, 0), Photo(1, 0));
            db.WallPanels.AddRange(centre, side);
            if (replaced)
            {
                db.WallPanels.Add(Photo(1, 1));
            }

            (await db.Walls.SingleAsync()).CurrentGeneration = 1;
            (await db.Holds.SingleAsync(x => x.Id == kept)).WallPanelId = centre.Id;
            (await db.Holds.SingleAsync(x => x.Id == other)).WallPanelId = side.Id;
            (await db.Boulders.SingleAsync()).IsHistoric = true;
            await db.SaveChangesAsync();
        }

        Assert.Equal(expected, await h.WallService.RestoreBouldersForUnchangedHoldAsync(kept));
        Assert.Equal(replaced, await IsHistoricAsync(h, boulder));
    }

    /// <summary>A boulder on two holds of the wall.</summary>
    private static async Task<(Guid Boulder, Guid Kept, Guid Other)> SeedAsync(WallTestHarness h)
    {
        var holds = await h.SeedWallAsync(holdCount: 2);
        await using var db = h.CreateContext();
        Boulder boulder = new() { WallId = h.WallId, Name = "Two holds", CreatedByUserId = h.Owner.Id };
        db.Boulders.Add(boulder);
        db.BoulderHolds.AddRange(holds.Select(x => new BoulderHold { BoulderId = boulder.Id, HoldId = x.Id }));
        await db.SaveChangesAsync();
        return (boulder.Id, holds[0].Id, holds[1].Id);
    }

    private static async Task<bool> IsHistoricAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Boulders.Where(b => b.Id == id).Select(b => b.IsHistoric).SingleAsync();
    }
}
