// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>App admins merge duplicate manufacturers and products: nothing is deleted, products and holds follow.</summary>
public sealed class HoldProductMergeTests
{
    private static HoldProductAdminService Admin(WallTestHarness h) =>
        new(h.DbContextFactory, h.CurrentUser, Substitute.For<IKioskContext>(), NullLogger<HoldProductAdminService>.Instance);

    [Fact]
    public async Task OnlyAnAppAdmin_Merges()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var a = await HoldProductServiceTests.Service(h).EnsureAsync(h.WallId, "Euro Holds", "Jug");
        var b = await HoldProductServiceTests.Service(h).EnsureAsync(h.WallId, "Euro Holds Ltd", "Jug");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(h).MergeManufacturersAsync(b.ManufacturerId, a.ManufacturerId));
    }

    [Fact]
    public async Task MergingManufacturers_MovesProducts_MergesSameNamedOnes_AndTheHoldsFollow()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 2);
        await HoldProductServiceTests.MakeAppAdminAsync(h, h.ActingUser);
        var products = HoldProductServiceTests.Service(h);
        var keep = await products.EnsureAsync(h.WallId, "Euro Holds", "Jug");
        var dupe = await products.EnsureAsync(h.WallId, "Euro Holds Ltd", "jug");
        var other = await products.EnsureAsync(h.WallId, "Euro Holds Ltd", "Crimp");
        await products.UpdateAsync(dupe.Id, "jug", "https://example.com/jug");
        await SetProductAsync(h, holds[0], dupe.Id);
        var revision = await RevisionAsync(h, holds[0].Id);
        await HoldProductServiceTests.MakeAppAdminAsync(h, h.ActingUser);

        var moved = await Admin(h).MergeManufacturersAsync(dupe.ManufacturerId, keep.ManufacturerId);

        Assert.Equal(1, moved);
        await using var db = h.CreateContext();
        var hold = await db.Holds.AsNoTracking().SingleAsync(x => x.Id == holds[0].Id);
        Assert.Equal(keep.Id, hold.HoldProductId);
        Assert.Equal(revision + 1, hold.Revision);
        Assert.Equal(keep.ManufacturerId, (await db.HoldProducts.SingleAsync(p => p.Id == other.Id)).ManufacturerId);
        Assert.Equal(keep.Id, (await db.HoldProducts.SingleAsync(p => p.Id == dupe.Id)).MergedIntoId);
        Assert.Equal(keep.ManufacturerId, (await db.HoldManufacturers.SingleAsync(m => m.Id == dupe.ManufacturerId)).MergedIntoId);
        Assert.Equal("https://example.com/jug", (await products.GetAsync(keep.Id))!.BuyUrl);
        Assert.True(await db.WallChanges.AnyAsync(c => c.WallId == h.WallId && c.Kind == FeedKinds.WallResync));
    }

    [Fact]
    public async Task AMergedProductsOldId_StillResolves_AndCanStillBeSetOnAHold()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        await HoldProductServiceTests.MakeAppAdminAsync(h, h.ActingUser);
        var products = HoldProductServiceTests.Service(h);
        var a = await products.EnsureAsync(h.WallId, "Euro Holds", "Jug");
        var b = await products.EnsureAsync(h.WallId, "Euro Holds", "Jugg");
        var c = await products.EnsureAsync(h.WallId, "Euro Holds", "Juggg");
        await HoldProductServiceTests.MakeAppAdminAsync(h, h.ActingUser);
        await Admin(h).MergeProductsAsync(a.Id, b.Id);
        await Admin(h).MergeProductsAsync(b.Id, c.Id);

        Assert.Equal(c.Id, (await products.GetAsync(a.Id))!.Id);
        await SetProductAsync(h, holds[0], a.Id);
        await using var db = h.CreateContext();
        Assert.Equal(c.Id, (await db.Holds.SingleAsync(x => x.Id == holds[0].Id)).HoldProductId);
        await Assert.ThrowsAsync<UserFacingException>(() => Admin(h).MergeProductsAsync(a.Id, c.Id));
    }

    [Fact]
    public async Task LookAlikeNames_AreListed_AndARenameToATakenNameIsRefused()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        await HoldProductServiceTests.MakeAppAdminAsync(h, h.ActingUser);
        var products = HoldProductServiceTests.Service(h);
        var a = await products.EnsureAsync(h.WallId, "Euro Holds", "Jug");
        var b = await products.EnsureAsync(h.WallId, "Euro Holds Ltd", "Jug");
        await products.EnsureAsync(h.WallId, "Kilter", "Jug");
        await HoldProductServiceTests.MakeAppAdminAsync(h, h.ActingUser);

        var pair = Assert.Single(await Admin(h).LikelyDuplicatesAsync());
        Assert.Equal(new[] { "Euro Holds", "Euro Holds Ltd" }, new[] { pair.A.Name, pair.B.Name }.Order());
        await Assert.ThrowsAsync<UserFacingException>(() => Admin(h).RenameManufacturerAsync(b.ManufacturerId, "euroholds"));
        await Admin(h).RenameManufacturerAsync(a.ManufacturerId, "EuroHolds");
        Assert.Equal("EuroHolds", (await products.GetAsync(a.Id))!.Manufacturer);
    }

    private static Task SetProductAsync(WallTestHarness h, Hold hold, Guid productId) =>
        h.WallService.UpdateHoldAsync(hold.Id, new HoldEdit
        {
            X = hold.X, Y = hold.Y, Radius = hold.Radius, Product = FieldUpdate<Guid?>.Set(productId),
        });

    private static async Task<int> RevisionAsync(WallTestHarness h, Guid holdId)
    {
        await using var db = h.CreateContext();
        return await db.Holds.Where(x => x.Id == holdId).Select(x => x.Revision).SingleAsync();
    }
}
