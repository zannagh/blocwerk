// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>A hold names its member of the set by an id: a rename keeps it, a removal never moves it, losses are asked first.</summary>
public sealed class WallProductSetTests
{
    [Fact]
    public async Task ARenameKeepsTheHold_AndANewNameNeverTakesARemovedId()
    {
        using var s = await WallProductScene.CreateAsync();
        var renamed = await s.ChangeAsync(s.H.WallId, Set(new(A, "Small"), new(B, "B")));
        Assert.Equal([A, B], renamed.SetMembers.Select(m => m.Id));

        var without = await s.ChangeAsync(s.H.WallId, Set(new(B, "B"), new(Guid.Empty, "A")), confirmed: 1);
        Assert.Equal(B, without.SetMembers[0].Id);
        Assert.DoesNotContain(without.SetMembers[1].Id, new[] { A, B });
    }

    [Fact]
    public async Task ARemovalThatLosesNames_IsRefusedUntilConfirmed()
    {
        using var s = await WallProductScene.CreateAsync();
        var refused = await Assert.ThrowsAsync<HoldSetNamesWouldBeLostException>(
            () => s.ChangeAsync(s.H.WallId, Set(new HoldSetMember(B, "B"))));
        Assert.Equal(1, refused.Holds);
        Assert.Equal(2, (await s.SeenOnAsync(s.H.WallId)).SetMembers.Count);

        await s.ChangeAsync(s.H.WallId, Set(new HoldSetMember(B, "B")), confirmed: 1);
        Assert.Equal(B, (await s.SeenOnAsync(s.H.WallId)).SetMembers.Single().Id);
    }

    [Fact]
    public async Task BackToTheSharedData_SaysFirstHowManyHoldsLoseTheirName()
    {
        using var s = await WallProductScene.CreateAsync();
        var mine = await s.ChangeAsync(
            s.H.WallId, Set(new(A, "A"), new(B, "B"), new(Guid.Empty, "C")));
        var c = mine.SetMembers[2].Id;
        await UpdateHoldAsync(s, s.Holds[0], setMember: FieldUpdate<Guid?>.Set(c));

        Assert.Equal(1, await s.Walls().CountLossesOfResetAsync(s.H.WallId, s.ProductId));
        await Assert.ThrowsAsync<HoldSetNamesWouldBeLostException>(() => s.ResetAsync(s.H.WallId));
        var back = await s.ResetAsync(s.H.WallId, confirmed: 1);
        Assert.Equal(WallProductFields.None, back.Own);
        Assert.Equal(2, back.SetMembers.Count);
    }

    [Fact]
    public async Task AHoldTakesOnlyAMemberOfItsWallsSet_AndAnotherProductForgetsIt()
    {
        using var s = await WallProductScene.CreateAsync();
        var hold = s.Holds[0];
        await Assert.ThrowsAsync<UserFacingException>(() => UpdateHoldAsync(s, hold, setMember: FieldUpdate<Guid?>.Set(Guid.NewGuid())));

        var other = await HoldProductServiceTests.Service(s.H).EnsureAsync(s.H.WallId, "Euro Holds", "Jug");
        await UpdateHoldAsync(s, hold, product: FieldUpdate<Guid?>.Set(other.Id), mount: FieldUpdate<HoldMounts?>.Set(HoldMounts.Bolt));
        var moved = await s.HoldAsync(hold.Id);
        Assert.Equal((null, HoldMounts.Bolt), (moved.SetMemberId, moved.Mount));
    }

    [Fact]
    public async Task AProductWithOneWay_RefusesTheOther()
    {
        using var s = await WallProductScene.CreateAsync();
        await s.ChangeAsync(s.H.WallId, new WallProductEdit { Mounts = FieldUpdate<HoldMounts>.Set(HoldMounts.Screw) });
        await Assert.ThrowsAsync<UserFacingException>(
            () => UpdateHoldAsync(s, s.Holds[0], mount: FieldUpdate<HoldMounts?>.Set(HoldMounts.Bolt)));
    }

    [Fact]
    public void CopiesOfAHoldCarryMemberAndMount_AndAChangedHoldForgetsThem()
    {
        var hold = new Hold { HoldProductId = Guid.NewGuid(), SetMemberId = Guid.NewGuid(), Mount = HoldMounts.Screw };
        var clone = hold.Clone();
        Assert.Equal((hold.SetMemberId, hold.Mount), (clone.SetMemberId, clone.Mount));

        var written = new Hold();
        HoldFields.Write(hold, written);
        Assert.Equal((hold.SetMemberId, hold.Mount), (written.SetMemberId, written.Mount));

        clone.ForgetMountedHold();
        Assert.Equal((null, null), (clone.SetMemberId, clone.Mount));
    }

    [Fact]
    public void LinkedTwinsExchangeThem()
    {
        var product = Guid.NewGuid();
        var first = new Hold { HoldProductId = product, SetMemberId = A, Mount = HoldMounts.Bolt };
        var twin = new Hold { HoldProductId = product };
        LinkedHoldSyncRules.Apply([first, twin], new HoldSyncReport());

        Assert.Equal((A, HoldMounts.Bolt), (twin.SetMemberId, twin.Mount));

        var before = first.Clone();
        first.SetMemberId = B;
        first.Mount = HoldMounts.Screw;
        Assert.True(HoldPropertySync.CopyChangedMounting(before, first, twin));
        Assert.Equal((B, HoldMounts.Screw), (twin.SetMemberId, twin.Mount));
    }

    private static Task UpdateHoldAsync(
        WallProductScene s, Hold hold, FieldUpdate<Guid?> product = default, FieldUpdate<Guid?> setMember = default,
        FieldUpdate<HoldMounts?> mount = default) =>
        s.H.WallService.UpdateHoldAsync(hold.Id, new HoldEdit
        {
            X = hold.X, Y = hold.Y, Radius = hold.Radius, Product = product, SetMember = setMember, Mount = mount,
        });
}
