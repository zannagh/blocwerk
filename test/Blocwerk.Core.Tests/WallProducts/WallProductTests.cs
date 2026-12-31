// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>A wall's own version of a product: who may write it, and where it shows.</summary>
public sealed class WallProductTests
{
    [Fact]
    public async Task WallEditors_MayChange_MembersGuestsKiosksAndStrangers_MayNot()
    {
        using var s = await WallProductScene.CreateAsync();
        var owner = s.H.ActingUser;
        foreach (var role in new[] { WallRole.Member, WallRole.Guest })
        {
            s.H.ActingUser = await s.H.AddMemberAsync(role.ToString(), role);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.ChangeAsync(s.H.WallId, Link("https://no.example/")));
        }

        s.H.ActingUser = owner;
        await Assert.ThrowsAsync<KioskRestrictedException>(() => s.Walls(kiosk: true).UpdateAsync(s.H.WallId, s.ProductId, Link("https://no.example/"), null));

        s.H.ActingUser = await s.H.AddMemberAsync("moderator", WallRole.Moderator);
        var view = await s.ChangeAsync(s.H.WallId, Link("https://ours.example/"));
        Assert.Equal("https://ours.example/", view.BuyUrl);

        // A moderator of this wall only: not the other one.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.ChangeAsync(s.OtherWallId, Link("https://no.example/")));
    }

    [Fact]
    public async Task AChange_ShowsOnItsWallOnly_AndALaterSharedCorrectionStillArrives()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.H.WallId, Link("https://ours.example/"));

        Assert.Equal("https://ours.example/", (await s.SeenOnAsync(s.H.WallId)).BuyUrl);
        Assert.Equal("https://shared.example/", (await s.SeenOnAsync(s.OtherWallId)).BuyUrl);
        Assert.Equal("https://shared.example/", (await HoldProductServiceTests.Service(s.H).GetAsync(s.ProductId))!.BuyUrl);

        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);
        await HoldProductServiceTests.Service(s.H).UpdateAsync(s.ProductId, "Crimp XL", "https://shared2.example/");
        var here = await s.SeenOnAsync(s.H.WallId);
        Assert.Equal(("Crimp XL", "https://ours.example/"), (here.Name, here.BuyUrl));
    }

    [Fact]
    public async Task OnlyChangedFieldsAreStored_AndTheSharedValueEndsTheWallsOwn()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.H.WallId, Link("https://ours.example/"));
        await using (var db = s.H.DbContextFactory.CreateDbContext())
        {
            var own = await db.WallHoldProducts.SingleAsync();
            Assert.Equal((Entities.WallProductFields.BuyUrl, true, null), (own.Changed, own.InQueue, own.Name));
        }

        await s.ChangeAsync(s.H.WallId, Link("https://shared.example/"));
        await using var after = s.H.DbContextFactory.CreateDbContext();
        Assert.Empty(await after.WallHoldProducts.ToListAsync());
    }

    [Fact]
    public async Task AWaitingProduct_ShowsItsLinkOnTheWallItWasAddedOn_NotElsewhere()
    {
        using var s = await WallProductScene.CreateAsync();
        var products = HoldProductServiceTests.Service(s.H);
        var added = await products.EnsureAsync(s.H.WallId, "Euro Holds", "New Jug");
        await products.UpdateAsync(added.Id, "New Jug", "https://new.example/");

        s.H.ActingUser = await s.H.AddMemberAsync("climber", WallRole.Member);
        Assert.Equal("https://new.example/", (await s.Walls().GetAsync(s.H.WallId, added.Id))!.BuyUrl);
        Assert.Null((await HoldProductServiceTests.Service(s.H).GetAsync(added.Id))!.BuyUrl);
    }

    [Fact]
    public async Task ABadLinkIsRefused_AsOnTheSharedProduct()
    {
        using var s = await WallProductScene.CreateAsync();
        await Assert.ThrowsAsync<UserFacingException>(() => s.ChangeAsync(s.H.WallId, Link("javascript:alert(1)")));
        var twoEu = new WallProductEdit
        {
            Prices = FieldUpdate<IReadOnlyList<Entities.HoldPrice>?>.Set(
                [new(Entities.HoldPriceRegion.Eu, 5, "EUR"), new(Entities.HoldPriceRegion.Eu, 6, "EUR")]),
        };
        await Assert.ThrowsAsync<UserFacingException>(() => s.ChangeAsync(s.H.WallId, twoEu));
    }
}
