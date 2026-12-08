// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>The "Panel that wins for linked holds" wall setting: what it stores, and who may.</summary>
public class LinkedHoldWinnerServiceTests
{
    [Fact]
    public async Task Get_ListsPanelsByRowThenColumn_WithTheCentreAsDefault()
    {
        using var f = await TwoPanelsAsync();

        var setting = await f.WinnerService().GetAsync(f.WallId);

        Assert.Equal([new LinkedHoldPanelOption(0, 0, 1), new LinkedHoldPanelOption(1, 0, 2)], setting.Panels);
        Assert.Null(setting.Chosen);
        Assert.Equal((0, 0), setting.Default);
    }

    [Fact]
    public async Task Set_StoresTheCell_AndNullGoesBackToTheDefault()
    {
        using var f = await TwoPanelsAsync();
        var service = f.WinnerService();

        await service.SetAsync(f.WallId, (1, 0));

        Assert.Equal((1, 0), (await f.GetWallAsync()).WinnerCell());
        Assert.Equal((1, 0), (await service.GetAsync(f.WallId)).Chosen);

        await service.SetAsync(f.WallId, null);

        Assert.Null((await f.GetWallAsync()).WinnerCell());
    }

    [Fact]
    public async Task Set_ChangesNoHold_AndTheNextReconciliationUsesIt()
    {
        using var f = await LinkedHoldSyncFixture.CreateAsync();
        var main = await f.AddPanelAsync(0, 0);
        var second = await f.AddPanelAsync(1, 0);
        var a = await f.AddHoldAsync(main, h => h.Color = "red");
        var b = await f.AddHoldAsync(second, h => h.Color = "blue");
        await f.LinkAsync(a, b);

        await f.WinnerService().SetAsync(f.WallId, (1, 0));

        Assert.Equal("red", (await f.GetAsync(a)).Color);
        Assert.Equal("blue", (await f.GetAsync(b)).Color);

        await f.SyncAsync();

        Assert.Equal("blue", (await f.GetAsync(a)).Color);
    }

    [Fact]
    public async Task Get_ReadsAStoredCellThatNoLongerExistsAsDefault()
    {
        using var f = await TwoPanelsAsync();
        await f.SetWinnerPanelAsync(5, 5);

        Assert.Null((await f.WinnerService().GetAsync(f.WallId)).Chosen);
    }

    [Fact]
    public async Task OnePanelWall_ReportsAStoredCell_AndCanClearIt()
    {
        using var f = await LinkedHoldSyncFixture.CreateAsync();
        await f.AddPanelAsync(0, 0);
        await f.SetWinnerPanelAsync(1, 0);
        var service = f.WinnerService();
        Assert.True((await service.GetAsync(f.WallId)).IsStored);

        await service.SetAsync(f.WallId, null);

        Assert.False((await service.GetAsync(f.WallId)).IsStored);
        Assert.Null((await f.GetWallAsync()).WinnerCell());
    }

    [Fact]
    public async Task Set_RefusesACellWithoutAPanel()
    {
        using var f = await TwoPanelsAsync();

        await Assert.ThrowsAsync<UserFacingException>(() => f.WinnerService().SetAsync(f.WallId, (5, 5)));

        Assert.Null((await f.GetWallAsync()).WinnerCell());
    }

    [Fact]
    public async Task WallAdminWhoIsNotTheOwner_MaySet()
    {
        using var f = await TwoPanelsAsync();
        await f.ActAsAsync(WallRole.Admin);

        await f.WinnerService().SetAsync(f.WallId, (1, 0));

        Assert.Equal((1, 0), (await f.GetWallAsync()).WinnerCell());
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Moderator)]
    [InlineData(WallRole.Guest)]
    [InlineData(null)]
    public async Task OthersAreRefused(WallRole? role)
    {
        using var f = await TwoPanelsAsync();
        if (role is { } r)
        {
            await f.ActAsAsync(r);
        }
        else
        {
            f.ActAsStranger();
        }

        var service = f.WinnerService();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAsync(f.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SetAsync(f.WallId, (1, 0)));
        Assert.Null((await f.GetWallAsync()).WinnerCell());
    }

    [Fact]
    public async Task AKioskTabletIsRefused_EvenForTheOwner()
    {
        using var f = await TwoPanelsAsync();
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(f.WallId);
        var service = f.WinnerService(kiosk);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => service.GetAsync(f.WallId));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => service.SetAsync(f.WallId, (1, 0)));
        Assert.Null((await f.GetWallAsync()).WinnerCell());
    }

    private static async Task<LinkedHoldSyncFixture> TwoPanelsAsync()
    {
        var f = await LinkedHoldSyncFixture.CreateAsync();
        await f.AddPanelAsync(1, 0);
        await f.AddPanelAsync(0, 0);
        return f;
    }
}
