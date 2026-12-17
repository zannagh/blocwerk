// <copyright file="WallFirstSetupTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// Whether an update is a wall's first setup, and who may ask: only an admin off the kiosk reads it, as with
/// every other read of the update flow.
/// </summary>
public class WallFirstSetupTests
{
    [Fact]
    public async Task AWallWithNothingLive_IsFirstSetup()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await ClearWallPhotoAsync(h);

        Assert.True(await IsFirstSetupAsync(h));
    }

    [Fact]
    public async Task AWallWithItsOwnPhotoAndNoHolds_IsNotFirstSetup()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);

        Assert.False(await IsFirstSetupAsync(h));
    }

    [Fact]
    public async Task AWallWithALivePanelPhoto_IsNotFirstSetup()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await ClearWallPhotoAsync(h);
        await using (var db = h.CreateContext())
        {
            db.WallPanels.Add(new WallPanel { WallId = h.WallId, Col = 0, Row = 0, Generation = 0, Photo = [1, 2, 3], PhotoContentType = "image/jpeg" });
            await db.SaveChangesAsync();
        }

        Assert.False(await IsFirstSetupAsync(h));
    }

    [Fact]
    public async Task HasModelProposal_IsRefusedToAMember()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        await h.SeedWallAsync();
        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Service.HasModelProposalAsync(h.WallId));
    }

    [Fact]
    public async Task HasModelProposal_IsRefusedToAKiosk()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        using var s = new CaptureScenario(h, kiosk: KioskOn(h));

        await Assert.ThrowsAsync<KioskRestrictedException>(() => s.Service.HasModelProposalAsync(h.WallId));
    }

    [Fact]
    public async Task IsFirstSetup_IsRefusedToAMember()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(h, kiosk: null).IsFirstSetupAsync(h.WallId));
    }

    [Fact]
    public async Task IsFirstSetup_IsRefusedToAKiosk()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();

        await Assert.ThrowsAsync<KioskRestrictedException>(() => Service(h, KioskOn(h)).IsFirstSetupAsync(h.WallId));
    }

    private static async Task<bool> IsFirstSetupAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await WallFirstSetup.IsFirstSetupAsync(db, h.WallId);
    }

    private static async Task ClearWallPhotoAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var wall = await db.Walls.FirstAsync(w => w.Id == h.WallId);
        wall.Photo = null;
        await db.SaveChangesAsync();
    }

    private static IKioskContext KioskOn(WallTestHarness h)
    {
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(_ => h.WallId);
        return kiosk;
    }

    private static WallRefreshService Service(WallTestHarness h, IKioskContext? kiosk) =>
        new(
            h.DbContextFactory, h.CurrentUser, Substitute.For<IWallCaptureService>(), new WallRefreshQueue(),
            Substitute.For<IWallRefreshActorFactory>(), Substitute.For<ICaptureFileStore>(),
            NullLogger<WallRefreshService>.Instance, kioskContext: kiosk);
}
