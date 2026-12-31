// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>The admins' queue of walls' own changes, and their edit of the shared data.</summary>
public sealed class WallProductQueueTests
{
    [Fact]
    public async Task OnlyAppAdmins_SeeAndDecide()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.H.WallId, Link("https://ours.example/"));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(s).WallChangesAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(s).TakeOverAsync(s.H.WallId, s.ProductId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(s).DeclineAsync(s.H.WallId, s.ProductId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Admin(s).UpdateSharedAsync(s.ProductId, new SharedProductEdit()));
    }

    [Fact]
    public async Task TakingOver_MakesItShared_AndTheWallsOwnFieldsGo()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.H.WallId, Link("https://ours.example/"));
        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);

        var change = Assert.Single(await Admin(s).WallChangesAsync());
        Assert.Equal(("https://shared.example/", "https://ours.example/"), (change.Shared.BuyUrl, change.Wall.BuyUrl));
        await Admin(s).TakeOverAsync(s.H.WallId, s.ProductId, change.Version);

        Assert.Equal("https://ours.example/", (await s.SeenOnAsync(s.OtherWallId)).BuyUrl);
        Assert.Empty(await Admin(s).WallChangesAsync());
        await using var db = s.H.DbContextFactory.CreateDbContext();
        Assert.Empty(await db.WallHoldProducts.ToListAsync());
    }

    [Fact]
    public async Task Declining_KeepsItOnTheWall_OutOfTheQueue_UntilItChangesAgain()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.H.WallId, Link("https://ours.example/"));
        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);
        var seen = Assert.Single(await Admin(s).WallChangesAsync()).Version;

        await s.ChangeAsync(s.H.WallId, Link("https://newer.example/"));
        await Assert.ThrowsAsync<UserFacingException>(() => Admin(s).DeclineAsync(s.H.WallId, s.ProductId, seen));

        var version = Assert.Single(await Admin(s).WallChangesAsync()).Version;
        await Admin(s).DeclineAsync(s.H.WallId, s.ProductId, version);
        Assert.Empty(await Admin(s).WallChangesAsync());
        Assert.Equal("https://newer.example/", (await s.SeenOnAsync(s.H.WallId)).BuyUrl);
        Assert.Equal("https://shared.example/", (await s.SeenOnAsync(s.OtherWallId)).BuyUrl);
    }

    [Fact]
    public async Task ATakeOverOrSharedEdit_ThatLosesNamesElsewhere_IsAskedFirst_AndDoesNothingUntilThen()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.OtherWallId, Set(new(A, "A"), new(B, "B"), new(Guid.Empty, "C")));
        await HoldProductServiceTests.MakeAppAdminAsync(s.H, s.H.ActingUser);
        var onlyB = new SharedProductEdit { SetMembers = FieldUpdate<IReadOnlyList<HoldSetMember>?>.Set([new(B, "B")]) };

        var refused = await Assert.ThrowsAsync<HoldSetNamesWouldBeLostException>(() => Admin(s).UpdateSharedAsync(s.ProductId, onlyB));
        Assert.Equal(1, refused.Holds);
        Assert.Equal(2, (await HoldProductServiceTests.Service(s.H).GetAsync(s.ProductId))!.SetMembers.Count);

        await Admin(s).UpdateSharedAsync(s.ProductId, onlyB, confirmedLosses: 1);
        var version = Assert.Single(await Admin(s).WallChangesAsync()).Version;
        await Admin(s).TakeOverAsync(s.OtherWallId, s.ProductId, version);

        // The ids stay the same: the hold that named A names it again.
        var shared = (await HoldProductServiceTests.Service(s.H).GetAsync(s.ProductId))!;
        Assert.Equal([A, B], shared.SetMembers.Take(2).Select(m => m.Id));
        Assert.Equal(A, (await s.HoldAsync(s.Holds[0].Id)).SetMemberId);
    }

    internal static HoldProductAdminService Admin(WallProductScene s) => new(
        s.H.DbContextFactory, s.H.CurrentUser, Substitute.For<Abstractions.IKioskContext>(), NullLogger<HoldProductAdminService>.Instance);
}
