// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>What a merge does to shapes on either side, and what its preview says.</summary>
public sealed class HoldModelMergeTests
{
    [Fact]
    public async Task TheKeptProductsShapes_FollowTheSetAWallBringsAlong_ByName()
    {
        using var s = await HoldModelScene.CreateAsync();
        var member = Guid.NewGuid();
        var kept = await KeptAsync(s, new HoldSetMember(member, "A"));
        await s.Service().SetModelAsync(s.WallId, kept, member, HoldModelScene.Glb());
        await s.Wall.ChangeAsync(s.WallId, Set(new HoldSetMember(A, "A"), new HoldSetMember(B, "B"), new HoldSetMember(Guid.NewGuid(), "C")));

        // The wall's own set of the merged product comes along, under the kept product's ids where the names are the same.
        await (await HoldModelServiceTests.AdminAsync(s)).MergeProductsAsync(s.ProductId, kept, confirmedLosses: 2);

        var model = Assert.Single((await s.Service().GetAsync(s.WallId, kept))!.Models);
        Assert.Equal(member, model.SetMember);
        var seen = (await s.Service().GetAsync(s.WallId, kept))!;
        Assert.Contains(seen.SetMembers, m => m.Id == member && m.Name == "A");
        Assert.Single(s.StoredFiles());
    }

    [Fact]
    public async Task ThePreviewSaysWhichShapesGo()
    {
        using var s = await HoldModelScene.CreateAsync();
        var gone = (await HoldProductServiceTests.Service(s.Wall.H).EnsureAsync(s.WallId, "Euro Holds", "Pocket")).Id;
        await s.Service().SetModelAsync(s.WallId, gone, null, HoldModelScene.Glb(SKColors.Blue));
        var admin = await HoldModelServiceTests.AdminAsync(s);

        var preview = await admin.PreviewProductMergeAsync(gone, s.ProductId);

        Assert.Contains(preview.Notes, n => n.Contains("1 3D shape goes", StringComparison.Ordinal));
        Assert.Single(s.StoredFiles());
    }

    [Fact]
    public async Task TheSweep_MovesAShapeLeftOnAMergedProduct()
    {
        using var s = await HoldModelScene.CreateAsync();
        var gone = (await HoldProductServiceTests.Service(s.Wall.H).EnsureAsync(s.WallId, "Euro Holds", "Pocket")).Id;
        var kept = (await HoldProductServiceTests.Service(s.Wall.H).EnsureAsync(s.WallId, "Euro Holds", "Sloper")).Id;
        await s.Service().SetModelAsync(s.WallId, gone, null, HoldModelScene.Glb());

        // As a version without shapes merges: the row is left behind.
        await using (var db = s.Wall.H.CreateContext())
        {
            (await db.HoldProducts.SingleAsync(p => p.Id == gone)).MergedIntoId = kept;
            await db.SaveChangesAsync();
        }

        await HoldModelSweeps.RunAsync(s);

        Assert.Single((await s.Service().GetAsync(s.WallId, kept))!.Models);
        Assert.Single(s.StoredFiles());
    }

    [Fact]
    public async Task TheQueue_ShowsAtMostTenOfAWallAtOnce()
    {
        using var s = await HoldModelScene.CreateAsync();
        var members = Enumerable.Range(0, 11).Select(i => new HoldSetMember(Guid.NewGuid(), $"{i}")).ToList();
        await using (var db = s.Wall.H.CreateContext())
        {
            (await db.HoldProducts.SingleAsync(p => p.Id == s.ProductId)).SetMembers = members;
            await db.SaveChangesAsync();
        }

        foreach (var member in members)
        {
            await s.Service().SetModelAsync(s.WallId, s.ProductId, member.Id, HoldModelScene.Glb());
        }

        await s.Service().SetModelAsync(s.Wall.OtherWallId, s.ProductId, members[0].Id, HoldModelScene.Glb(SKColors.Blue));

        var queue = await (await HoldModelServiceTests.AdminAsync(s)).ModelChangesAsync();

        Assert.Equal(10, queue.Count(c => c.WallId == s.WallId));
        Assert.Single(queue, c => c.WallId == s.Wall.OtherWallId);
    }

    private static async Task<Guid> KeptAsync(HoldModelScene s, HoldSetMember member)
    {
        var kept = (await HoldProductServiceTests.Service(s.Wall.H).EnsureAsync(s.WallId, "Euro Holds", "Jug")).Id;
        await using var db = s.Wall.H.CreateContext();
        var product = await db.HoldProducts.SingleAsync(p => p.Id == kept);
        (product.Approval, product.SetMembers) = (HoldApproval.Approved, [member]);
        await db.SaveChangesAsync();
        return kept;
    }
}
