// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.Services.HoldProducts.Shapes;
using Blocwerk.Core.Tests.WallProducts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SkiaSharp;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>Linking a scanned shape: who may, what each wall shows, set members, the admin's queue, merges and files.</summary>
public sealed class HoldModelServiceTests
{
    [Fact]
    public async Task AWallEditor_Links_AndOnlyThatWallShowsIt()
    {
        using var s = await HoldModelScene.CreateAsync();

        var view = await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb());

        var model = Assert.Single(view.Models);
        Assert.Equal((A, true), (model.SetMember, model.OwnOfThisWall));
        Assert.Empty(await s.SeenOnAsync(s.Wall.OtherWallId));
        var file = await s.Service().ModelAsync(s.WallId, s.ProductId, model.Sha256, null);
        Assert.Equal(model.Bytes, new FileInfo(file!.Path).Length);
        Assert.Null(await s.Service().ModelAsync(s.Wall.OtherWallId, s.ProductId, model.Sha256, null));
    }

    [Fact]
    public async Task AStranger_NeitherLinks_NorReads_AndTheWallTabletDoesNotLink()
    {
        using var s = await HoldModelScene.CreateAsync();
        var sha = (await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb())).Models[0].Sha256;
        await Assert.ThrowsAsync<KioskRestrictedException>(() => s.Service(kiosk: true).SetModelAsync(s.WallId, s.ProductId, B, HoldModelScene.Glb()));
        s.Wall.H.ActingUser = new User { Identifier = "stranger", DisplayName = "stranger" };

        await Assert.ThrowsAnyAsync<Exception>(() => s.Service().SetModelAsync(s.WallId, s.ProductId, B, HoldModelScene.Glb()));
        await Assert.ThrowsAnyAsync<Exception>(() => s.Service().RemoveModelAsync(s.WallId, s.ProductId, A));
        Assert.Null(await s.Service().ModelAsync(s.WallId, s.ProductId, sha, null));
        Assert.Single(s.StoredFiles());
    }

    [Fact]
    public async Task ASetNeedsItsHold_AndARefusedFileLeavesNothing()
    {
        using var s = await HoldModelScene.CreateAsync();

        var unnamed = await Assert.ThrowsAsync<HoldModelMemberMissingException>(
            () => s.Service().SetModelAsync(s.WallId, s.ProductId, null, HoldModelScene.Glb()));
        Assert.Equal("This product is a set. Say which hold of the set this shape is.", unnamed.Message);
        await Assert.ThrowsAsync<WallProductChangedException>(() => s.Service().SetModelAsync(s.WallId, s.ProductId, Guid.NewGuid(), HoldModelScene.Glb()));
        await Assert.ThrowsAnyAsync<UserFacingException>(() => s.Service().SetModelAsync(s.WallId, s.ProductId, A, [1, 2, 3]));

        Assert.Empty(s.StoredFiles());
    }

    [Fact]
    public async Task LinkingAgain_Replaces_AndUnlinkingLeavesNoFile()
    {
        using var s = await HoldModelScene.CreateAsync();
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb());
        var second = await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb(SKColors.Blue));

        Assert.Single(second.Models);
        Assert.Single(s.StoredFiles());

        var after = await s.Service().RemoveModelAsync(s.WallId, s.ProductId, A);

        Assert.Empty(after.Models);
        Assert.Empty(s.StoredFiles());
    }

    [Fact]
    public async Task ASetHoldTheWallRemoves_TakesItsShapeAlong()
    {
        using var s = await HoldModelScene.CreateAsync();
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb());

        await s.Service().UpdateAsync(s.WallId, s.ProductId, Set(new HoldSetMember(B, "B")), await s.Wall.VersionAsync(s.WallId), 1);

        Assert.Empty(await s.SeenOnAsync(s.WallId));
        Assert.Empty(s.StoredFiles());
    }

    [Fact]
    public async Task TakenOver_ItIsEverybodys_AndTheWallsOwnComesOnTop()
    {
        using var s = await HoldModelScene.CreateAsync();
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb());
        var admin = await AdminAsync(s);
        var change = Assert.Single(await admin.ModelChangesAsync());
        Assert.Equal(("A", false), (change.SetMemberName, change.ReplacesShared));

        await admin.TakeOverModelAsync(change.ModelId, change.Version);

        var other = Assert.Single(await s.SeenOnAsync(s.Wall.OtherWallId));
        Assert.False(other.OwnOfThisWall);
        Assert.Empty(await admin.ModelChangesAsync());

        var own = await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb(SKColors.Blue));
        Assert.True(Assert.Single(own.Models).OwnOfThisWall);
        Assert.False(Assert.Single((await s.Service().RemoveModelAsync(s.WallId, s.ProductId, A)).Models).OwnOfThisWall);
        Assert.Single(s.StoredFiles());
    }

    [Fact]
    public async Task Declined_ItStaysOnItsWall_AndOnlyAnAppAdminDecides()
    {
        using var s = await HoldModelScene.CreateAsync();
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb());
        var outsider = new HoldProductAdminService(
            s.Wall.H.DbContextFactory, s.Wall.H.CurrentUser, Substitute.For<IKioskContext>(), NullLogger<HoldProductAdminService>.Instance, s.Files);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => outsider.ModelChangesAsync());
        var admin = await AdminAsync(s);
        var change = Assert.Single(await admin.ModelChangesAsync());

        await admin.DeclineModelAsync(change.ModelId, change.Version);

        Assert.Empty(await admin.ModelChangesAsync());
        Assert.Single(await s.SeenOnAsync(s.WallId));
        Assert.Empty(await s.SeenOnAsync(s.Wall.OtherWallId));
    }

    [Fact]
    public async Task AMergedProductsShapes_MoveToTheHoldOfTheSameName()
    {
        using var s = await HoldModelScene.CreateAsync();
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb());
        await s.Service().SetModelAsync(s.WallId, s.ProductId, B, HoldModelScene.Glb(SKColors.Blue));
        var kept = (await HoldProductServiceTests.Service(s.Wall.H).EnsureAsync(s.WallId, "Euro Holds", "Jug")).Id;
        var member = Guid.NewGuid();
        await using (var db = s.Wall.H.CreateContext())
        {
            var product = await db.HoldProducts.SingleAsync(p => p.Id == kept);
            (product.Approval, product.SetMembers) = (HoldApproval.Approved, [new HoldSetMember(member, "a")]);
            await db.SaveChangesAsync();
        }

        await (await AdminAsync(s)).MergeProductsAsync(s.ProductId, kept, confirmedLosses: 2);

        var model = Assert.Single((await s.Service().GetAsync(s.WallId, kept))!.Models);
        Assert.Equal(member, model.SetMember);
        Assert.Single(s.StoredFiles());
    }

    [Fact]
    public async Task ARemoveAtAMergedProductsAddress_NeverTakesAShapeTheCallerHasNotSeen()
    {
        using var s = await HoldModelScene.CreateAsync();
        var catalogue = HoldProductServiceTests.Service(s.Wall.H);
        var gone = (await catalogue.EnsureAsync(s.WallId, "Euro Holds", "Pocket")).Id;
        var kept = (await catalogue.EnsureAsync(s.WallId, "Euro Holds", "Sloper")).Id;
        var seen = Assert.Single((await s.Service().SetModelAsync(s.WallId, gone, null, HoldModelScene.Glb())).Models).Sha256;
        await using (var db = s.Wall.H.CreateContext())
        {
            (await db.HoldProducts.SingleAsync(p => p.Id == kept)).Approval = HoldApproval.Approved;
            await db.SaveChangesAsync();
        }

        await (await AdminAsync(s)).MergeProductsAsync(gone, kept);
        var newer = Assert.Single(
            (await s.Service().SetModelAsync(s.WallId, kept, null, HoldModelScene.Glb(SKColors.Blue))).Models).Sha256;

        await Assert.ThrowsAsync<WallProductChangedException>(() => s.Service().RemoveModelAsync(s.WallId, gone, null, seen));
        await Assert.ThrowsAsync<WallProductChangedException>(() => s.Service().RemoveModelAsync(s.WallId, gone, null));
        Assert.Equal(newer, Assert.Single((await s.Service().GetAsync(s.WallId, kept))!.Models).Sha256);
        Assert.Single(s.StoredFiles());

        Assert.Empty((await s.Service().RemoveModelAsync(s.WallId, gone, null, newer)).Models);
        Assert.Empty(s.StoredFiles());

        // Nothing is left to match.
        await Assert.ThrowsAsync<WallProductChangedException>(() => s.Service().RemoveModelAsync(s.WallId, kept, null, newer));
    }

    [Fact]
    public async Task ADeletedWallsFiles_GoWithTheSweep()
    {
        using var s = await HoldModelScene.CreateAsync();
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb());
        await using var db = s.Wall.H.CreateContext();
        await db.HoldProductModels.ExecuteDeleteAsync();

        Assert.Equal(0, await s.Files.SweepAsync(db, TimeSpan.FromHours(1)));
        Assert.Equal(1, await s.Files.SweepAsync(db, TimeSpan.Zero));
        Assert.Empty(s.StoredFiles());
    }

    internal static async Task<HoldProductAdminService> AdminAsync(HoldModelScene s)
    {
        await HoldProductServiceTests.MakeAppAdminAsync(s.Wall.H, s.Wall.H.ActingUser);
        return new HoldProductAdminService(
            s.Wall.H.DbContextFactory, s.Wall.H.CurrentUser, Substitute.For<IKioskContext>(), NullLogger<HoldProductAdminService>.Instance, s.Files);
    }
}
