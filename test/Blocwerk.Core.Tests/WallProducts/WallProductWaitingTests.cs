// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Attention;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Removal;
using Blocwerk.Core.Tests.Attention;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>A wall's change in the queue waits for an app admin like any product, and leaves it with its wall.</summary>
public sealed class WallProductWaitingTests
{
    [Fact]
    public async Task WallChanges_WaitUnderTheirProduct_OnceHoweverManyWalls()
    {
        using var s = await WallProductScene.CreateAsync();
        var admin = await AdminAsync(s);
        await s.ChangeAsync(s.H.WallId, WallProductScene.Link("https://one.example/"));

        var one = Assert.Single(await ProductEntriesAsync(s, admin));
        Assert.Equal((s.ProductId, "/administration/hold-products"), (one.Id, one.Link));
        Assert.StartsWith("A wall's change", one.Detail);

        await s.ChangeAsync(s.OtherWallId, WallProductScene.Link("https://two.example/"));
        Assert.Equal("Changes by 2 walls to this product wait", Assert.Single(await ProductEntriesAsync(s, admin)).Detail);
    }

    [Fact]
    public async Task AProductThatWaitsItself_OrWasMerged_IsNotListedTwice()
    {
        using var s = await WallProductScene.CreateAsync();
        var admin = await AdminAsync(s);
        await s.ChangeAsync(s.H.WallId, WallProductScene.Link("https://one.example/"));

        await OnProductAsync(s, p => p.Approval = HoldApproval.Waiting);
        Assert.DoesNotContain("wall", Assert.Single(await ProductEntriesAsync(s, admin)).Detail);

        await OnProductAsync(s, p => (p.Approval, p.MergedIntoId) = (HoldApproval.Approved, p.Id));
        Assert.Empty(await ProductEntriesAsync(s, admin));
    }

    [Fact]
    public async Task ADeletedWall_AndAStrippedSection_LeaveNoChangeWaiting()
    {
        using var s = await WallProductScene.CreateAsync();
        var admin = await AdminAsync(s);
        await s.ChangeAsync(s.H.WallId, WallProductScene.Link("https://one.example/"));
        await s.ChangeAsync(s.OtherWallId, WallProductScene.Link("https://two.example/"));
        await using var db = s.H.DbContextFactory.CreateDbContext();
        db.CurrentUserId = Guid.Empty;

        // A section of a deleted gym that has a logged boulder stays as a row: its holds and changes go.
        db.Boulders.Add(new Core.Entities.Boulder { WallId = s.H.WallId, Name = "Logged", CreatedByUserId = s.H.ActingUser.Id });
        await db.SaveChangesAsync();
        await GymRemovalSections.StripAsync(db, [s.H.WallId], removeNames: false, CancellationToken.None);
        Assert.True(await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == s.H.WallId));
        Assert.Equal([s.OtherWallId], await db.WallHoldProducts.Select(o => o.WallId).ToListAsync());

        db.ChangeTracker.Clear();
        db.Walls.Remove(await db.Walls.SingleAsync(w => w.Id == s.OtherWallId));
        await db.SaveChangesAsync();
        Assert.Empty(await db.WallHoldProducts.ToListAsync());
        Assert.Empty(await ProductEntriesAsync(s, admin));
    }

    private static async Task<Core.Entities.User> AdminAsync(WallProductScene s) =>
        await Gyms.GymKit.AccountAsync(s.H, "products-admin", appAdmin: true);

    // The count is checked against the list on every read (AttentionKit.KindsAsync).
    private static async Task<List<AttentionEntry>> ProductEntriesAsync(WallProductScene s, Core.Entities.User admin)
    {
        await AttentionKit.KindsAsync(s.H, admin);
        var list = await AttentionKit.As(s.H, admin).ListAsync();
        return [.. list.Entries.Where(e => e.Kind == AttentionKind.HoldProduct)];
    }

    private static async Task OnProductAsync(WallProductScene s, Action<Core.Entities.HoldProduct> change)
    {
        await using var db = s.H.DbContextFactory.CreateDbContext();
        db.CurrentUserId = Guid.Empty;
        change(await db.HoldProducts.SingleAsync(p => p.Id == s.ProductId));
        await db.SaveChangesAsync();
    }
}
