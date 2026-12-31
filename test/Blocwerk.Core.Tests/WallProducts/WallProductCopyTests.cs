// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.Tests.Demo;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>Merge, split, a wall update and the demo copy carry a hold's place in its set.</summary>
public sealed class WallProductCopyTests : IDisposable
{
    private readonly WallTestHarness harness = new();

    public void Dispose() => harness.Dispose();

    [Fact]
    public void AMergeFillsMemberAndMount_FromAHoldOfTheSameProductOnly()
    {
        var product = Guid.NewGuid();
        var removed = new Hold { HoldProductId = product, SetMemberId = A, Mount = HoldMounts.Bolt };
        var same = new Hold { HoldProductId = product };
        var other = new Hold { HoldProductId = Guid.NewGuid() };

        HoldMergeRules.MergeFlags(same, removed);
        HoldMergeRules.MergeFlags(other, removed);

        Assert.Equal((A, HoldMounts.Bolt), (same.SetMemberId, same.Mount));
        Assert.Equal((null, null), (other.SetMemberId, other.Mount));
    }

    [Fact]
    public async Task ASplit_LeavesTheNameOnTheKeptPart_AndBothPartsMountedAsBefore()
    {
        var s = await HoldDuplicateScenario.CreateAsync(harness);
        var hold = await s.AddHoldAsync(0.5, 0.5, 0.05, auto: true, shape: HoldToolSeed.Octagon(0.05));
        var product = await HoldProductServiceTests.Service(harness).EnsureAsync(harness.WallId, "Euro Holds", "Crimp");
        await using (var db = harness.CreateContext())
        {
            var stored = await db.Holds.SingleAsync(h => h.Id == hold);
            (stored.HoldProductId, stored.SetMemberId, stored.Mount) = (product.Id, A, HoldMounts.Screw);
            await db.SaveChangesAsync();
        }

        var result = await s.MergeSplit().SplitAsync(harness.WallId, hold, [new(0.51, 0.3), new(0.51, 0.7)], []);

        var holds = await s.HoldsAsync();
        Assert.Equal((A, HoldMounts.Screw), (holds[hold].SetMemberId, holds[hold].Mount));
        Assert.Equal((null, HoldMounts.Screw), (holds[result.OtherHoldId].SetMemberId, holds[result.OtherHoldId].Mount));
    }

    [Fact]
    public async Task AWallUpdate_CarriesTheHoldsPlaceToItsNewSelf()
    {
        var old = (await harness.SeedWallAsync(holdCount: 1))[0];
        var product = await HoldProductServiceTests.Service(harness).EnsureAsync(harness.WallId, "Euro Holds", "Crimp");
        Guid staged;
        await using (var db = harness.CreateContext())
        {
            var stored = await db.Holds.SingleAsync(h => h.Id == old.Id);
            (stored.HoldProductId, stored.SetMemberId, stored.Mount) = (product.Id, A, HoldMounts.Bolt);
            var panel = new WallPanel { WallId = harness.WallId, StagedPhoto = [1, 2, 3], StagedPhotoContentType = "image/jpeg", Generation = 1 };
            var twin = new Hold { WallId = harness.WallId, WallPanelId = panel.Id, X = 0.5, Y = 0.5, Radius = 0.02, Generation = 1, IsAutoDetected = true };
            db.AddRange(panel, twin);
            await db.SaveChangesAsync();
            staged = twin.Id;
        }

        await PanelUpdateCarryFixture.Service(harness).PromoteAsync(
            harness.WallId, PanelUpdateCarryFixture.Confirm(new CarryoverDecision(old.Id, CarryKind.Carried, staged)));

        await using var after = harness.CreateContext();
        var carried = await after.Holds.AsNoTracking().SingleAsync(h => h.Id == staged);
        Assert.Equal((product.Id, A, HoldMounts.Bolt), (carried.HoldProductId, carried.SetMemberId, carried.Mount));
    }

    [Fact]
    public async Task ANewHold_IsSavedWithTheMemberAndMountItWasGiven()
    {
        await harness.SeedWallAsync(holdCount: 0);
        var product = await HoldProductServiceTests.Service(harness).EnsureAsync(harness.WallId, "Euro Holds", "Crimp");
        await using (var seed = harness.CreateContext())
        {
            (await seed.HoldProducts.SingleAsync()).SetMembers = [new HoldSetMember(A, "A")];
            await seed.SaveChangesAsync();
        }

        var added = await harness.WallService.AddHoldAsync(
            harness.WallId, 0.4, 0.4, 0.02, null, productId: product.Id, place: new HoldSetPlace(A, HoldMounts.Screw));

        await using var db = harness.CreateContext();
        var stored = await db.Holds.AsNoTracking().SingleAsync(h => h.Id == added.Id);
        Assert.Equal((A, HoldMounts.Screw), (stored.SetMemberId, stored.Mount));
    }

    [Fact]
    public async Task TheDemoCopy_KeepsTheHoldsPlace_AndLeavesTheWallsOwnVersionBehind()
    {
        var seeded = await DemoSourceScenario.SeedAsync(harness);
        var product = await HoldProductServiceTests.Service(harness).EnsureAsync(harness.WallId, "Euro Holds", "Crimp");
        await using (var db = harness.CreateContext())
        {
            var hold = await db.Holds.SingleAsync(h => h.Id == seeded.LiveHold);
            (hold.HoldProductId, hold.SetMemberId, hold.Mount) = (product.Id, A, HoldMounts.Bolt);
            db.WallHoldProducts.Add(new WallHoldProduct { WallId = harness.WallId, ProductId = product.Id, Changed = WallProductFields.Name, Name = "Typed here" });
            await db.SaveChangesAsync();
        }

        var copy = await DemoSourceScenario.CopyAsync(harness);

        await using var after = harness.CreateContext();
        var copied = await after.Holds.AsNoTracking().SingleAsync(h => h.WallId == copy.WallId && h.HoldProductId == product.Id);
        Assert.Equal((A, HoldMounts.Bolt), (copied.SetMemberId, copied.Mount));
        Assert.False(await after.WallHoldProducts.AnyAsync(o => o.WallId == copy.WallId));
    }
}
