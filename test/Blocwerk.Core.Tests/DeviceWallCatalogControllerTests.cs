// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>/api/v1/walls/{w}/boulder-styles</c> and <c>/hold-types</c> for the companion app: the wall's admins read the whole
/// catalog, add, rename and hide through the web's services; everybody else and a kiosk are refused. Who may call at all is
/// <see cref="DeviceApiRoutePostureTests"/>.
/// </summary>
public sealed class DeviceWallCatalogControllerTests
{
    private const int FirstOwn = 1 << 16;

    [Fact]
    public async Task AnAdmin_AddsRenamesAndHidesAStyle_AndOnlyWhatIsSentChanges()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var api = Styles(h);
        var empty = Catalog(await api.Get(h.WallId, default));
        Assert.Equal(BoulderStyles.All.Count, empty.Entries.Count);
        Assert.Equal(new DeviceWallCatalogEntry((int)BoulderStyle.Warmup, "Warmup", false, false), empty.Entries[0]);
        Assert.Equal(BoulderStyles.MaxCustom, empty.CanAdd);

        var added = Catalog(await api.Post(h.WallId, new DeviceWallCatalogAdd(" Slab "), default));
        Assert.Equal(new DeviceWallCatalogEntry(FirstOwn, "Slab", false, true), added.Entries[^1]);
        Assert.Equal(BoulderStyles.MaxCustom - 1, added.CanAdd);

        var hidden = Catalog(await api.Put(h.WallId, FirstOwn, new DeviceWallCatalogChange(null, true), default));
        Assert.Equal(("Slab", true), (hidden.Entries[^1].Name, hidden.Entries[^1].Hidden));
        var renamed = Catalog(await api.Put(h.WallId, FirstOwn, new DeviceWallCatalogChange("Slabby", null), default));
        Assert.Equal(("Slabby", true), (renamed.Entries[^1].Name, renamed.Entries[^1].Hidden));
        var shown = Catalog(await api.Put(h.WallId, FirstOwn, new DeviceWallCatalogChange(null, false), default));
        Assert.Equal(("Slabby", false), (shown.Entries[^1].Name, shown.Entries[^1].Hidden));
    }

    [Fact]
    public async Task AnAdmin_AddsRenamesAndHidesAHoldType()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        h.ActingUser = await h.AddMemberAsync("admin@test", WallRole.Admin);
        var api = HoldTypes(h);
        Assert.Equal(BoulderHoldTypes.All.Count, Catalog(await api.Get(h.WallId, default)).Entries.Count);

        await api.Post(h.WallId, new DeviceWallCatalogAdd("Mono"), default);
        var changed = Catalog(await api.Put(h.WallId, FirstOwn, new DeviceWallCatalogChange("Monos", true), default));

        Assert.Equal(new DeviceWallCatalogEntry(FirstOwn, "Monos", true, true), changed.Entries[^1]);
        Assert.Equal(BoulderHoldTypes.MaxCustom - 1, changed.CanAdd);
    }

    [Fact]
    public async Task AnAddSentAgain_IsRefusedWithTheServicesSentence_AndMakesNoSecondOne()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await Styles(h).Post(h.WallId, new DeviceWallCatalogAdd("Slab"), default);
        await HoldTypes(h).Post(h.WallId, new DeviceWallCatalogAdd("Mono"), default);

        Assert.Equal("There is already a style called slab.", Refused(await Styles(h).Post(h.WallId, new DeviceWallCatalogAdd("slab"), default), 400));
        Assert.Equal("There is already a hold type called Mono.", Refused(await HoldTypes(h).Post(h.WallId, new DeviceWallCatalogAdd("Mono"), default), 400));

        await using var db = h.CreateContext();
        Assert.Equal((1, 1), (await db.WallStyles.CountAsync(), await db.WallHoldTypes.CountAsync()));
    }

    [Fact]
    public async Task ARefusedName_AFullWall_ABuiltInOne_AndAnUnknownFlag()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var api = Styles(h);
        for (var i = 0; i < BoulderStyles.MaxCustom; i++)
        {
            await api.Post(h.WallId, new DeviceWallCatalogAdd($"Own {i}"), default);
        }

        Assert.Equal(0, Catalog(await api.Get(h.WallId, default)).CanAdd);
        Refused(await api.Post(h.WallId, new DeviceWallCatalogAdd("One more"), default), 400);
        Refused(await api.Put(h.WallId, FirstOwn, new DeviceWallCatalogChange("  ", true), default), 400);
        Assert.False(Catalog(await api.Get(h.WallId, default)).Entries.Single(e => e.Flag == FirstOwn).Hidden);
        Refused(await api.Put(h.WallId, (int)BoulderStyle.Warmup, new DeviceWallCatalogChange(null, true), default), 400);
        Refused(await api.Put(h.WallId, 3, new DeviceWallCatalogChange(null, true), default), 404);
        Refused(await HoldTypes(h).Put(h.WallId, FirstOwn, new DeviceWallCatalogChange("Mono", null), default), 404);
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Moderator)]
    [InlineData(WallRole.Guest)]
    public async Task AMemberWithoutTheRole_Gets403_AndNothingChanges(WallRole role)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await Styles(h).Post(h.WallId, new DeviceWallCatalogAdd("Slab"), default);
        h.ActingUser = await h.AddMemberAsync("someone@test", role);

        foreach (var answer in await EveryRouteAsync(h, h.WallId))
        {
            Assert.Equal(DeviceWallRefusal.AdminsOnly, Refused(answer, 403));
        }

        await AssertOnlySlabAsync(h);
    }

    [Fact]
    public async Task AStranger_SeesNoWall()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await Styles(h).Post(h.WallId, new DeviceWallCatalogAdd("Slab"), default);
        foreach (var answer in await EveryRouteAsync(h, Guid.NewGuid()))
        {
            Assert.IsType<NotFoundResult>(answer);
        }

        await using (var db = h.CreateContext())
        {
            var stranger = new User { Identifier = "stranger@test", DisplayName = "Stranger" };
            db.Users.Add(stranger);
            await db.SaveChangesAsync();
            h.ActingUser = stranger;
        }

        foreach (var answer in await EveryRouteAsync(h, h.WallId))
        {
            Assert.IsType<NotFoundResult>(answer);
        }

        await AssertOnlySlabAsync(h);
    }

    [Fact]
    public async Task AKiosk_IsRefused_EvenForTheOwner()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await Styles(h).Post(h.WallId, new DeviceWallCatalogAdd("Slab"), default);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(h.WallId);

        foreach (var answer in await EveryRouteAsync(h, h.WallId, kiosk))
        {
            Refused(answer, 403);
        }

        await AssertOnlySlabAsync(h);
    }

    private static async Task<IActionResult[]> EveryRouteAsync(WallTestHarness h, Guid wallId, IKioskContext? kiosk = null)
    {
        var styles = Styles(h, kiosk);
        var holdTypes = HoldTypes(h, kiosk);
        var add = new DeviceWallCatalogAdd("Mine");
        var change = new DeviceWallCatalogChange("Mine", true);
        return
        [
            await styles.Get(wallId, default),
            await styles.Post(wallId, add, default),
            await styles.Put(wallId, FirstOwn, change, default),
            await holdTypes.Get(wallId, default),
            await holdTypes.Post(wallId, add, default),
            await holdTypes.Put(wallId, FirstOwn, change, default),
        ];
    }

    private static async Task AssertOnlySlabAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var style = await db.WallStyles.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(("Slab", false), (style.Name, style.IsHidden));
        Assert.Empty(await db.WallHoldTypes.IgnoreQueryFilters().ToListAsync());
    }

    private static DeviceWallCatalogResponse Catalog(IActionResult result) =>
        Assert.IsType<DeviceWallCatalogResponse>(Assert.IsType<OkObjectResult>(result).Value);

    private static string Refused(IActionResult result, int status)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        return Assert.IsType<ApiErrorResponse>(refused.Value).Message;
    }

    private static DeviceWallStylesController Styles(WallTestHarness h, IKioskContext? kiosk = null)
    {
        kiosk ??= Substitute.For<IKioskContext>();
        var service = new WallStyleService(h.DbContextFactory, h.CurrentUser, kiosk, NullLogger<WallStyleService>.Instance);
        return new(h.DbContextFactory, h.CurrentUser, kiosk, service) { ControllerContext = Device() };
    }

    private static DeviceWallHoldTypesController HoldTypes(WallTestHarness h, IKioskContext? kiosk = null)
    {
        kiosk ??= Substitute.For<IKioskContext>();
        var service = new WallHoldTypeService(h.DbContextFactory, h.CurrentUser, kiosk, NullLogger<WallHoldTypeService>.Instance);
        return new(h.DbContextFactory, h.CurrentUser, kiosk, service) { ControllerContext = Device() };
    }

    private static ControllerContext Device() =>
        new() { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } };
}
