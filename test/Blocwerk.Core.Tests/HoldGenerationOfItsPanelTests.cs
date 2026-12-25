// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Blocwerk.Core.Tests.VirtualHoldKit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A panel's holds are read by the panel's own generation. A wall update that re-shot only some panels leaves the others
/// at an older one, so a hold saved there takes the panel's generation, not the wall's: else no list shows it.
/// </summary>
public sealed class HoldGenerationOfItsPanelTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task AHoldAddedToAPanel_IsInItsList(int wallGeneration)
    {
        using var f = await SeedAsync(wallGeneration);

        var id = await Panels(f).AddPanelHoldAsync(f.Harness.WallId, f.PanelId, 0.3, 0.3, 0.02);

        await AssertListedAsync(f, id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task AnOldVirtualHoldWithoutAPanel_MadeActual_IsInTheList(int wallGeneration)
    {
        using var f = await SeedAsync(wallGeneration);
        var id = await AddVirtualAsync(f, change: h => (h.WallPanelId, h.Generation) = (null, wallGeneration));

        await f.Harness.WallService.PromoteVirtualHoldAsync(id);

        await AssertListedAsync(f, id);
    }

    [Fact]
    public async Task AnOldVirtualHoldThatGotItsPanelLater_MadeActual_IsInTheList()
    {
        using var f = await SeedAsync(wallGeneration: 1);
        var id = await AddVirtualAsync(f, change: h => h.Generation = 1);

        await f.Harness.WallService.PromoteVirtualHoldAsync(id);

        await AssertListedAsync(f, id);
    }

    [Fact]
    public async Task AVirtualHold_MadeActualOntoAHoldSavedWithTheWallsGeneration_IsInTheList()
    {
        using var f = await SeedAsync(wallGeneration: 1);
        var id = await AddVirtualAsync(f);
        await using (var db = f.Harness.CreateContext())
        {
            await db.Holds.Where(h => h.Id == f.Centre.Id).ExecuteUpdateAsync(s => s.SetProperty(h => h.Generation, 1));
        }

        await f.Harness.WallService.MergeVirtualHoldAsync(id, f.Centre.Id);

        await AssertListedAsync(f, id);
    }

    [Fact]
    public async Task AHoldAddedToAPanelANewerPhotoReplaced_IsRefused()
    {
        using var f = await SeedAsync(wallGeneration: 1);
        await using (var db = f.Harness.CreateContext())
        {
            db.WallPanels.Add(new WallPanel { WallId = f.Harness.WallId, Col = 0, Row = 0, Generation = 1, Photo = [1], PhotoContentType = "image/jpeg" });
            await db.SaveChangesAsync();
        }

        var refused = await Assert.ThrowsAsync<UserFacingException>(
            () => Panels(f).AddPanelHoldAsync(f.Harness.WallId, f.PanelId, 0.3, 0.3, 0.02));

        Assert.Equal(LiveWallHolds.PanelReplaced, refused.Message);
        await using var check = f.Harness.CreateContext();
        Assert.False(await check.Holds.AnyAsync(h => h.X == 0.3));
    }

    /// <summary>The fixture's wall, its panels at generation 0, the wall at <paramref name="wallGeneration"/>.</summary>
    private static async Task<PanelCropFixture> SeedAsync(int wallGeneration)
    {
        var f = new PanelCropFixture();
        await f.SeedAsync();
        await using var db = f.Harness.CreateContext();
        await db.Walls.Where(w => w.Id == f.Harness.WallId).ExecuteUpdateAsync(s => s.SetProperty(w => w.CurrentGeneration, wallGeneration));
        return f;
    }

    private static async Task AssertListedAsync(PanelCropFixture f, Guid id)
    {
        Assert.Contains(await Panels(f).GetPanelHoldEntitiesAsync(f.Harness.WallId, f.PanelId), h => h.Id == id);
        Assert.Contains(await Panels(f).GetPanelHoldsAsync(f.Harness.WallId, f.PanelId, includeStaged: false), h => h.Id == id);
    }

    private static WallPanelService Panels(PanelCropFixture f) => new(
        f.Harness.DbContextFactory, f.Harness.CurrentUser, f.Harness.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance);
}
