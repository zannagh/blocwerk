// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A hold can still name a merged product (a journal revert writes an old id back, an edit can race a merge): reads
/// follow the merges to the live product, however many steps, and stop on a loop; a revert stores the live one.
/// </summary>
public sealed class HoldProductResolutionTests
{
    [Fact]
    public async Task AChainOfMerges_ResolvesToTheLiveProduct_AndALoopStops()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (a, b, c) = await ThreeProductsAsync(h);
        await MergeRowAsync(h, a, b);
        await MergeRowAsync(h, b, c);

        await using (var db = h.CreateContext())
        {
            Assert.Equal(c, await HoldProductQueries.ResolveAsync(db, a));
            Assert.Null(await HoldProductQueries.ResolveAsync(db, Guid.NewGuid()));
        }

        await MergeRowAsync(h, c, a);
        await using (var db = h.CreateContext())
        {
            Assert.NotNull(await HoldProductQueries.ResolveAsync(db, a));
        }
    }

    [Fact]
    public async Task TheHoldsDocument_NamesAndListsTheLiveProduct_OfAHoldThatStillNamesAMergedOne()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        var (a, _, c) = await ThreeProductsAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Holds.Where(x => x.Id == hold.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.HoldProductId, a));
        }

        await MergeRowAsync(h, a, c);

        await using var read = h.CreateContext();
        var document = await HoldsDocumentBuilder.BuildAsync(read, h.WallId, default);
        Assert.Equal(c, document!.Holds.Single().Product);
        Assert.Equal(c, Assert.Single(document.Products!).Id);
    }

    [Fact]
    public async Task UndoingAnEdit_StoresTheLiveProduct_WhenTheOldOneWasMergedMeanwhile()
    {
        using var f = await LinkedHoldSyncFixture.CreateAsync();
        var panel = await f.AddPanelAsync(0, 0);
        var hold = await f.AddHoldAsync(panel);
        var (a, b, c) = await ThreeProductsAsync(f);
        await f.EditAsync(hold, e => e with { Product = FieldUpdate<Guid?>.Set(a) });
        await f.EditAsync(hold, e => e with { Product = FieldUpdate<Guid?>.Set(b) });
        await MergeRowAsync(f, a, c);
        var second = (await f.BatchesAsync("hold-edit")).OrderBy(x => x.CreatedAt).Last();

        var reverted = await f.RevertAsync(second.Id);

        Assert.True(reverted.Reverted, reverted.Error);
        Assert.Equal(c, (await f.GetAsync(hold)).HoldProductId);
    }

    private static Task<(Guid A, Guid B, Guid C)> ThreeProductsAsync(WallTestHarness h) => ThreeProductsAsync(h.CreateContext);

    private static Task<(Guid A, Guid B, Guid C)> ThreeProductsAsync(LinkedHoldSyncFixture f) =>
        ThreeProductsAsync(() => f.Journalling.CreateDbContext());

    private static async Task<(Guid A, Guid B, Guid C)> ThreeProductsAsync(Func<Blocwerk.Core.Data.BlocwerkDbContext> context)
    {
        await using var db = context();
        var maker = new HoldManufacturer { Name = "Euro Holds" };
        db.HoldManufacturers.Add(maker);
        var products = new[] { "A", "B", "C" }.Select(n => new HoldProduct { ManufacturerId = maker.Id, Name = n }).ToList();
        db.HoldProducts.AddRange(products);
        await db.SaveChangesAsync();
        return (products[0].Id, products[1].Id, products[2].Id);
    }

    private static Task MergeRowAsync(WallTestHarness h, Guid from, Guid into) => MergeRowAsync(h.CreateContext, from, into);

    private static Task MergeRowAsync(LinkedHoldSyncFixture f, Guid from, Guid into) =>
        MergeRowAsync(() => f.Journalling.CreateDbContext(), from, into);

    // What a merge leaves on the row, written directly: the raced and reverted states these reads must cope with.
    private static async Task MergeRowAsync(Func<Blocwerk.Core.Data.BlocwerkDbContext> context, Guid from, Guid into)
    {
        await using var db = context();
        await db.HoldProducts.Where(p => p.Id == from).ExecuteUpdateAsync(u => u.SetProperty(p => p.MergedIntoId, into));
    }
}
