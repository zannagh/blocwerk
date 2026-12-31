// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SkiaSharp;

namespace Blocwerk.Core.Tests;

/// <summary>The shared hold products: finding or making them by name, who may edit one, and what an edit accepts.</summary>
public sealed class HoldProductServiceTests
{
    public static HoldProductService Service(WallTestHarness h, bool kiosk = false)
    {
        var context = Substitute.For<IKioskContext>();
        context.IsKiosk.Returns(kiosk);
        return new HoldProductService(h.DbContextFactory, h.CurrentUser, context, NullLogger<HoldProductService>.Instance);
    }

    [Fact]
    public async Task ANameTypedDifferently_FindsTheSameManufacturerAndProduct()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var products = Service(h);

        var first = await products.EnsureAsync(h.WallId, "Euro Holds", "Big Jug 3");
        var again = await products.EnsureAsync(h.WallId, " eurohOLDS ", "big-jug 3");

        Assert.Equal(first.Id, again.Id);
        Assert.Equal("Euro Holds", again.Manufacturer);
        Assert.Single(await products.ListManufacturersAsync());
    }

    [Fact]
    public async Task AddingAProduct_LogsIdsWithoutNames()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        const string maker = "Sample Maker";
        const string name = "Sample Jug";
        var logger = new CapturingLogger<HoldProductService>();
        var service = new HoldProductService(h.DbContextFactory, h.CurrentUser, Substitute.For<IKioskContext>(), logger);

        var product = await service.EnsureAsync(h.WallId, maker, name);

        var line = Assert.Single(logger.Lines.Where(l => l.Level == LogLevel.Information)).Message;
        Assert.DoesNotContain(maker, line);
        Assert.DoesNotContain(name, line);
        Assert.Contains(product.Id.ToString(), line);
        Assert.Contains(product.ManufacturerId.ToString(), line);
    }

    [Fact]
    public async Task AMember_CannotAddProducts_ButAModeratorCan()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        h.ActingUser = await h.AddMemberAsync("member", WallRole.Member);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug"));

        h.ActingUser = await h.AddMemberAsync("moderator", WallRole.Moderator);
        Assert.Equal("Jug", (await Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug")).Name);
        await Assert.ThrowsAsync<KioskRestrictedException>(() => Service(h, kiosk: true).EnsureAsync(h.WallId, "X", "Y"));
    }

    [Fact]
    public async Task OnlyTheCreatorAndAppAdmins_MayEdit_NotTheAdminOfAWallWhoseHoldIsIt()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var owner = h.ActingUser;
        var creator = await h.AddMemberAsync("creator", WallRole.Moderator);
        var other = await h.AddMemberAsync("other", WallRole.Moderator);
        h.ActingUser = creator;
        var product = await Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");
        Assert.True(await Service(h).CanEditAsync(product.Id));

        // The wall's owner points a hold at it: they may use it, never change it for every other gym.
        h.ActingUser = owner;
        await h.WallService.UpdateHoldAsync(holds[0].Id, new HoldEdit
        {
            X = holds[0].X, Y = holds[0].Y, Radius = holds[0].Radius, Product = FieldUpdate<Guid?>.Set(product.Id),
        });
        Assert.False(await Service(h).CanEditAsync(product.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(h).UpdateAsync(product.Id, "Jug", "https://evil.example/"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(h).SetImageAsync(product.Id, null));

        h.ActingUser = other;
        Assert.False(await Service(h).CanEditAsync(product.Id));
        await MakeAppAdminAsync(h, other);
        Assert.True(await Service(h).CanEditAsync(product.Id));
        Assert.Equal("https://example.com/jug", (await Service(h).UpdateAsync(product.Id, "Jug", "https://example.com/jug")).BuyUrl);
    }

    [Theory]
    [InlineData("Jug\nadded by admin")]
    [InlineData("Jug\radded by admin")]
    [InlineData("Jug\u0085added by admin")]
    [InlineData("Jug\u001b[2K")]
    [InlineData("Jug\u2028added by admin")]
    [InlineData("Jug\u2029added by admin")]
    public async Task ANameWithALineBreakOrControlCharacterInside_IsRefused_WhereverItIsTyped(string name)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var product = await Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");
        var admin = new HoldProductAdminService(
            h.DbContextFactory, h.CurrentUser, Substitute.For<IKioskContext>(), NullLogger<HoldProductAdminService>.Instance);

        await RefusedAsync("product", () => Service(h).EnsureAsync(h.WallId, "Euro Holds", name));
        await RefusedAsync("manufacturer", () => Service(h).EnsureAsync(h.WallId, name, "Sloper"));
        await RefusedAsync("product", () => Service(h).UpdateAsync(product.Id, name, null));
        await RefusedAsync("manufacturer", () => admin.RenameManufacturerAsync(product.ManufacturerId, name));

        await using var db = h.CreateContext();
        Assert.Equal(("Euro Holds", "Jug"), ((await db.HoldManufacturers.SingleAsync()).Name, (await db.HoldProducts.SingleAsync()).Name));

        static async Task RefusedAsync(string what, Func<Task> act) =>
            Assert.Equal($"A {what} name can't contain line breaks or other control characters.", (await Assert.ThrowsAsync<UserFacingException>(act)).Message);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com/jug")]
    [InlineData("example.com/jug")]
    public async Task ABuyLink_MustBeAWebAddress(string url)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var product = await Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");

        await Assert.ThrowsAsync<UserFacingException>(() => Service(h).UpdateAsync(product.Id, "Jug", url));

        var saved = await Service(h).UpdateAsync(product.Id, "Jug XL", " https://example.com/jug ");
        Assert.Equal(("Jug XL", "https://example.com/jug"), (saved.Name, saved.BuyUrl));
    }

    [Fact]
    public async Task APicture_IsStoredWithItsHash_AndANonImageOrAnOversizedOneIsRefused()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var product = await Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");

        await Assert.ThrowsAsync<UserFacingException>(() => Service(h).SetImageAsync(product.Id, [1, 2, 3, 4]));
        await Assert.ThrowsAsync<UserFacingException>(() => Service(h).SetImageAsync(product.Id, Picture(1024)));
        await Assert.ThrowsAsync<UserFacingException>(() => Service(h).SetImageAsync(product.Id, new byte[HoldProductImage.MaxBytes + 1]));

        var saved = await Service(h).SetImageAsync(product.Id, Picture(64));
        Assert.Equal(64, saved.ImageSha!.Length);
        Assert.Null((await Service(h).SetImageAsync(product.Id, null)).ImageSha);
    }

    internal static byte[] Picture(int edge)
    {
        using var bitmap = new SKBitmap(edge, edge);
        bitmap.Erase(SKColors.Orange);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 80);
        return data.ToArray();
    }

    internal static async Task MakeAppAdminAsync(WallTestHarness h, User user)
    {
        await using var db = h.CreateContext();
        await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, IdentityRole.Admin));
    }
}
