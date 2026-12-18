// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Blocwerk.Core.Tests.Public.PublicWallKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The per-wall "public" flag: the owner only (not another admin), only with the instance switch on and the whole
/// checklist, never the demo wall or from a kiosk tablet, each change with its audit entry, and off at once.
/// </summary>
public sealed class PublicWallServiceTests
{
    [Fact]
    public async Task TheOwner_MakesTheWallPublic_AndPrivateAgain_EachWithAnAuditEntry()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = Service(h);

        Assert.Equal(new PublicWallState(true, false), await service.StateAsync(h.WallId));
        await service.MakePublicAsync(h.WallId, Confirmed);
        await service.MakePublicAsync(h.WallId, Confirmed);
        Assert.Equal(new PublicWallState(true, true), await service.StateAsync(h.WallId));
        Assert.Equal(WallReadGrantKind.Public, await GrantAsync(h, PublicWallsSwitch.On));

        await service.MakePrivateAsync(h.WallId);
        await service.MakePrivateAsync(h.WallId);

        Assert.Equal(new PublicWallState(true, false), await service.StateAsync(h.WallId));
        Assert.Equal(WallReadGrantKind.None, await GrantAsync(h, PublicWallsSwitch.On));
        Assert.Equal(
            [(ActivityType.WallMadePublic, h.Owner.Id), (ActivityType.WallMadePrivate, h.Owner.Id)],
            await AuditAsync(h));
    }

    [Theory]
    [InlineData(WallRole.Admin)]
    [InlineData(WallRole.Moderator)]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task AnybodyButTheOwner_IsRefused_AnAdminIncluded(WallRole role)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await Service(h).MakePublicAsync(h.WallId, Confirmed);
        h.ActingUser = await h.AddMemberAsync("other@test", role);
        var service = Service(h);

        Assert.Equal(PublicWallState.Hidden, await service.StateAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.MakePrivateAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.MakePublicAsync(h.WallId, Confirmed));

        Assert.True(await FlagAsync(h));
        Assert.Single(await AuditAsync(h));
    }

    [Fact]
    public async Task WithTheSwitchOff_TheSettingIsHidden_AndGoingPublicIsRefused()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = Service(h, PublicWallsSwitch.Off);

        Assert.Equal(PublicWallState.Hidden, await service.StateAsync(h.WallId));
        var ex = await Assert.ThrowsAsync<UserFacingException>(() => service.MakePublicAsync(h.WallId, Confirmed));

        Assert.Equal(PublicWallService.SwitchedOff, ex.Message);
        Assert.False(await FlagAsync(h));
        Assert.Empty(await AuditAsync(h));
    }

    [Fact]
    public async Task AWallFlaggedPublic_ReadsAsPrivate_OnceTheSwitchIsOff_AndCanStillBeMadePrivate()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await Service(h).MakePublicAsync(h.WallId, Confirmed);

        Assert.Equal(WallReadGrantKind.None, await GrantAsync(h, PublicWallsSwitch.Off));
        await using (var closed = new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.Off).CreateDbContext())
        {
            Assert.Empty(await closed.Walls.ToListAsync());
        }

        Assert.Equal(new PublicWallState(true, true, SwitchedOn: false), await Service(h, PublicWallsSwitch.Off).StateAsync(h.WallId));
        await Service(h, PublicWallsSwitch.Off).MakePrivateAsync(h.WallId);

        Assert.False(await FlagAsync(h));
        Assert.Equal(PublicWallState.Hidden, await Service(h, PublicWallsSwitch.Off).StateAsync(h.WallId));
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task AnIncompleteChecklist_IsRefused(bool visitors, bool photos, bool setters)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);

        var ex = await Assert.ThrowsAsync<UserFacingException>(
            () => Service(h).MakePublicAsync(h.WallId, new PublicWallChecklist(visitors, photos, setters)));

        Assert.Equal(PublicWallService.ChecklistRefusal, ex.Message);
        Assert.False(await FlagAsync(h));
    }

    [Fact]
    public async Task TheDemoWall_IsClosed_AndItsSettingHidden()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsDemo, true));
        }

        var ex = await Assert.ThrowsAsync<UserFacingException>(() => Service(h).MakePublicAsync(h.WallId, Confirmed));

        Assert.Equal(PublicWallService.DemoRefusal, ex.Message);
        Assert.Equal(PublicWallState.Hidden, await Service(h).StateAsync(h.WallId));
        Assert.False(await FlagAsync(h));
    }

    [Fact]
    public async Task AKioskTablet_ChangesNothing_EvenActingAsTheOwner()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(h.WallId);
        var service = Service(h, kiosk: kiosk);

        Assert.Equal(PublicWallState.Hidden, await service.StateAsync(h.WallId));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => service.MakePublicAsync(h.WallId, Confirmed));
        Assert.False(await FlagAsync(h));
    }
}
