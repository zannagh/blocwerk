// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>
/// The former "3D scan updates" wall setting, kept for the released app: it always reads Scan with the way back open, and
/// setting it changes nothing. Who may read and set it is checked as before.
/// </summary>
public class WallUpdateModeTests
{
    [Fact]
    public async Task AnyWall_ReadsScan_AndSettingItChangesNothing()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await h.SeedWallAsync();
        h.ActingUser = await h.AddMemberAsync("admin", WallRole.Admin);

        Assert.Equal(new WallUpdateModeView(WallUpdateMode.Scan, CanSwitchToPanels: true), await s.Modes.GetAsync(h.WallId));
        Assert.Equal(WallUpdateModeService.Always, await s.Modes.SetAsync(h.WallId, WallUpdateMode.Scan));
        Assert.Equal(WallUpdateModeService.Always, await s.Modes.SetAsync(h.WallId, WallUpdateMode.Panels));
        await using var db = h.CreateContext();
        Assert.Equal(WallUpdateMode.Panels, (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId)).UpdateMode);
    }

    [Theory]
    [InlineData(WallRole.Moderator)]
    [InlineData(WallRole.Member)]
    public async Task ModeratorsAndMembers_CannotSwitchIt(WallRole role)
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await h.SeedWallAsync();
        h.ActingUser = await h.AddMemberAsync("someone", role);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Modes.SetAsync(h.WallId, WallUpdateMode.Scan));
    }

    [Fact]
    public async Task AKioskTablet_CannotSwitchIt()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(h.WallId);
        using var s = new ScanScenario(h, kiosk);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => s.Modes.SetAsync(h.WallId, WallUpdateMode.Scan));
    }

    [Fact]
    public async Task AWallWithAnAppliedScan_IsNotTiedToIt()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        await using (var db = h.CreateContext())
        {
            var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId);
            wall.ActiveScanCaptureId = Guid.NewGuid();
            await db.SaveChangesAsync();
        }

        Assert.Equal(WallUpdateModeService.Always, await s.Modes.GetAsync(h.WallId));
        Assert.Equal(WallUpdateModeService.Always, await s.Modes.SetAsync(h.WallId, WallUpdateMode.Panels));
    }
}
