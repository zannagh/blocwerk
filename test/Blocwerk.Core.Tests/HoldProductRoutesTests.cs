// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Automation;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using static Blocwerk.Core.Tests.VirtualHoldKit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>/api/v1/hold-products</c> and <c>/api/v1/walls/{w}/hold-products</c>. A plain key and a wall key are refused by the
/// policy and filter that DeviceApiRoutePostureTests checks on every one of these routes.
/// </summary>
public sealed class HoldProductRoutesTests
{
    private const string Jug = """{"manufacturer":"EuroHolds","name":"Jug"}""";

    [Theory]
    [InlineData(null)]
    [InlineData(WallRole.Admin)]
    [InlineData(WallRole.Moderator)]
    public async Task AnEditor_MakesAProduct_AndFindsItByItsLetters_AndReadsIt(WallRole? role)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        if (role is { } r)
        {
            h.ActingUser = await h.AddMemberAsync($"{r}@test", r);
        }

        var api = Api(h);
        var made = Answer<DeviceHoldProduct>(await api.Ensure(h.WallId, Body<DeviceHoldProductRequest>(Jug), default));
        var found = Answer<DeviceHoldProduct>(await api.Ensure(
            h.WallId, Body<DeviceHoldProductRequest>("""{"manufacturer":"euro holds","name":"jug"}"""), default));

        Assert.Equal(("EuroHolds", "Jug", "Waiting"), (made.Manufacturer, made.Name, made.Approval));
        Assert.Equal(made, found);
        Assert.Equal(made, Answer<DeviceHoldProduct>(await api.Get(made.Id)));
        Assert.Equal([made], Answer<List<DeviceHoldProduct>>(await api.List(made.ManufacturerId)));
        Assert.Equal(
            [new DeviceHoldManufacturer(made.ManufacturerId, "EuroHolds")],
            Answer<List<DeviceHoldManufacturer>>(await api.Manufacturers()));
        await using var db = h.CreateContext();
        Assert.Equal((1, 1), (await db.HoldManufacturers.CountAsync(), await db.HoldProducts.CountAsync()));
    }

    [Fact]
    public async Task SomebodyElsesWaitingProduct_IsNotListed_AndReadsByNameOnly()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        h.ActingUser = await h.AddMemberAsync("creator", WallRole.Moderator);
        var made = Answer<DeviceHoldProduct>(await Api(h).Ensure(h.WallId, Body<DeviceHoldProductRequest>(Jug), default));
        await HoldProductServiceTests.Service(h).UpdateAsync(made.Id, "Jug", "https://example.com/jug");

        h.ActingUser = await h.AddMemberAsync("member", WallRole.Member);

        Assert.Empty(Answer<List<DeviceHoldProduct>>(await Api(h).List(made.ManufacturerId)));
        Assert.Empty(Answer<List<DeviceHoldManufacturer>>(await Api(h).Manufacturers()));
        var seen = Answer<DeviceHoldProduct>(await Api(h).Get(made.Id));
        Assert.Equal(("Jug", (string?)null, (string?)null, "Waiting"), (seen.Name, seen.BuyUrl, seen.ImageSha, seen.Approval));
    }

    [Fact]
    public async Task AListWithoutAManufacturer_Is400_AndAnUnknownProductIs404()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);

        Refused(await Api(h).List(null), 400, DeviceHoldProductsController.ManufacturerMissing);
        Assert.IsType<NotFoundResult>(await Api(h).Get(Guid.NewGuid()));
    }

    [Theory]
    [InlineData("{}", "Enter a manufacturer name.")]
    [InlineData("""{"manufacturer":"EuroHolds","name":null}""", "Enter a product name.")]
    [InlineData(
        """{"manufacturer":"EuroHolds","name":"www.example.com"}""",
        "A product name can't contain a web address. Put the shop's address in the buy link.")]
    [InlineData(
        """{"manufacturer":"EuroHolds","name":"Jug\nadded by admin"}""",
        "A product name can't contain line breaks or other control characters.")]
    [InlineData(
        """{"manufacturer":"Euro\r\nHolds","name":"Jug"}""",
        "A manufacturer name can't contain line breaks or other control characters.")]
    public async Task ARefusedName_Is400_AndNothingIsMade(string json, string message)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);

        Refused(await Api(h).Ensure(h.WallId, Body<DeviceHoldProductRequest>(json), default), 400, message);

        await AssertNothingMadeAsync(h);
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task WhoMayNotEditHolds_Gets403(WallRole role)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        h.ActingUser = await h.AddMemberAsync($"{role}@test", role);

        Refused(await Api(h).Ensure(h.WallId, Body<DeviceHoldProductRequest>(Jug), default), 403, DeviceWallRefusal.EditorsOnly);

        await AssertNothingMadeAsync(h);
    }

    [Fact]
    public async Task ANonMember_AndAnUnknownWall_Get404()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        Assert.IsType<NotFoundResult>(await Api(h).Ensure(Guid.NewGuid(), Body<DeviceHoldProductRequest>(Jug), default));
        h.ActingUser = await OutsiderAsync(h);

        Assert.IsType<NotFoundResult>(await Api(h).Ensure(h.WallId, Body<DeviceHoldProductRequest>(Jug), default));

        await AssertNothingMadeAsync(h);
    }

    private static DeviceHoldProductsController Api(WallTestHarness h) => new(
        HoldProductServiceTests.Service(h),
        Substitute.For<IWallHoldProductService>(),
        h.DbContextFactory,
        h.CurrentUser,
        AutomationApiFixture.Audit(h, AutomationApiFixture.Journal(h)))
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
    };

    private static async Task AssertNothingMadeAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        Assert.False(await db.HoldProducts.AnyAsync());
    }
}
