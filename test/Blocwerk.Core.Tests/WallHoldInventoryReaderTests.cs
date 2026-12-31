// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Inventory;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Who may see a wall's hold inventory (the wall page's rule: members and guests, a share link, a tablet or a visit of
/// that wall), and that it carries what the holds document carries: a waiting product by its name only.
/// </summary>
public sealed class WallHoldInventoryReaderTests
{
    [Theory]
    [InlineData(WallRole.Member, false)]
    [InlineData(WallRole.Guest, false)]
    [InlineData(WallRole.Moderator, true)]
    [InlineData(WallRole.Admin, true)]
    public async Task AMember_SeesIt_AndOnlyHoldEditorsGetTheEditorLink(WallRole role, bool editor)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 2);
        h.ActingUser = await h.AddMemberAsync($"{role}", role);

        var read = await Reader(h).ReadAsync(h.WallId, null);

        Assert.Equal((WallHoldInventoryStatus.Shown, editor, "Test Wall"), (read.Status, read.CanEditHolds, read.WallName));
        Assert.Equal(2, read.Holds!.Holds.Count);
    }

    [Fact]
    public async Task TheOwner_IsAnEditor_ButNotThroughAShareLink()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var token = await ShareTokenAsync(h);

        Assert.True((await Reader(h).ReadAsync(h.WallId, null)).CanEditHolds);
        var shared = await Reader(h).ReadAsync(h.WallId, token);
        Assert.Equal((WallHoldInventoryStatus.Shown, false), (shared.Status, shared.CanEditHolds));
    }

    [Fact]
    public async Task ASignedInNonMember_GetsNothing_AndNobodySignedIn_SignsInFirst()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        h.ActingUser = await OutsiderAsync(h);

        Assert.Equal(WallHoldInventoryStatus.NotFound, (await Reader(h).ReadAsync(h.WallId, null)).Status);
        Assert.Equal(WallHoldInventoryStatus.SignIn, (await Reader(h, Nobody()).ReadAsync(h.WallId, null)).Status);
        Assert.Equal(WallHoldInventoryStatus.NotFound, (await Reader(h).ReadAsync(Guid.NewGuid(), null)).Status);
    }

    [Fact]
    public async Task AShareLink_OpensIt_ForAnybody_OnlyWithTheWallsOwnToken()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var token = await ShareTokenAsync(h);

        Assert.Equal(WallHoldInventoryStatus.Shown, (await Reader(h, Nobody()).ReadAsync(h.WallId, token)).Status);
        Assert.Equal(WallHoldInventoryStatus.NotFound, (await Reader(h, Nobody()).ReadAsync(h.WallId, "not-the-token")).Status);
        h.ActingUser = await OutsiderAsync(h);
        Assert.Equal(WallHoldInventoryStatus.Shown, (await Reader(h).ReadAsync(h.WallId, token)).Status);
    }

    [Fact]
    public async Task ATablet_OrAVisit_SeesItsOwnWall_AndNoOther()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();

        var tablet = Kiosk(isKiosk: true, h.WallId);
        Assert.Equal(WallHoldInventoryStatus.Shown, (await Reader(h, Nobody(), tablet).ReadAsync(h.WallId, null)).Status);
        Assert.False((await Reader(h, Nobody(), tablet).ReadAsync(h.WallId, null)).CanEditHolds);
        Assert.Equal(WallHoldInventoryStatus.SignIn, (await Reader(h, Nobody(), Kiosk(true, Guid.NewGuid())).ReadAsync(h.WallId, null)).Status);

        // A tablet acting as the owner still reads only its own wall.
        Assert.Equal(WallHoldInventoryStatus.NotFound, (await Reader(h, null, Kiosk(true, Guid.NewGuid())).ReadAsync(h.WallId, null)).Status);

        var visit = Kiosk(isKiosk: false, h.WallId);
        Assert.Equal(WallHoldInventoryStatus.Shown, (await Reader(h, Nobody(), visit).ReadAsync(h.WallId, null)).Status);
    }

    [Fact]
    public async Task UpdateMode_HidesIt_FromEveryoneButWhoTurnedItOn()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await using (var db = h.CreateContext())
        {
            await db.Walls.Where(w => w.Id == h.WallId).ExecuteUpdateAsync(s => s
                .SetProperty(w => w.UnderMaintenance, true)
                .SetProperty(w => w.MaintenanceByUserId, h.Owner.Id));
        }

        Assert.Equal(WallHoldInventoryStatus.Shown, (await Reader(h).ReadAsync(h.WallId, null)).Status);
        h.ActingUser = await h.AddMemberAsync("member", WallRole.Member);
        Assert.Equal(WallHoldInventoryStatus.BeingUpdated, (await Reader(h).ReadAsync(h.WallId, null)).Status);
    }

    [Fact]
    public async Task AWaitingProduct_ShowsLinkAndPicture_OnTheWallItWasAddedOn()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        var creator = await h.AddMemberAsync("creator", WallRole.Moderator);
        h.ActingUser = creator;
        var products = HoldProductServiceTests.Service(h);
        var product = await products.EnsureAsync(h.WallId, "Euro Holds", "Jug");
        await products.UpdateAsync(product.Id, "Jug", "https://example.com/jug");
        await products.SetImageAsync(product.Id, HoldProductServiceTests.Picture(64));
        await h.WallService.UpdateHoldAsync(hold.Id, new HoldEdit { X = hold.X, Y = hold.Y, Radius = hold.Radius, Product = FieldUpdate<Guid?>.Set(product.Id) });

        var listed = Assert.Single((await Reader(h).ReadAsync(h.WallId, null)).Holds!.Products!);
        Assert.Equal(("Jug", "https://example.com/jug"), (listed.Name, listed.BuyUrl));
        Assert.NotNull(listed.WallImageSha);
        Assert.Equal(product.Id, Assert.Single((await Reader(h).ReadAsync(h.WallId, null)).Holds!.Holds).Product);
    }

    private static WallHoldInventoryReader Reader(WallTestHarness h, ICurrentUserService? user = null, IKioskContext? kiosk = null) =>
        new(h.DbContextFactory, user ?? h.CurrentUser, kiosk ?? Substitute.For<IKioskContext>());

    private static ICurrentUserService Nobody()
    {
        var nobody = Substitute.For<ICurrentUserService>();
        nobody.GetCurrentUserAsync().Returns<Task<User>>(_ => throw new UnauthorizedAccessException());
        return nobody;
    }

    // A tablet registered to (or a visit of) one wall.
    private static IKioskContext Kiosk(bool isKiosk, Guid wallId)
    {
        var context = Substitute.For<IKioskContext>();
        context.IsKiosk.Returns(isKiosk);
        context.KioskWallId.Returns(isKiosk ? wallId : null);
        context.VisitorWallId.Returns(isKiosk ? null : wallId);
        return context;
    }

    private static async Task<User> OutsiderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = "outsider", DisplayName = "Outsider" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static async Task<string> ShareTokenAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        await db.Walls.Where(w => w.Id == h.WallId).ExecuteUpdateAsync(s => s.SetProperty(w => w.ShareToken, "share-token"));
        return "share-token";
    }
}
