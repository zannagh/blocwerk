// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Blocwerk.Core.Services;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>Undoing what was done before a product merge brings a hold back under its set name.</summary>
public sealed class WallProductUndoMergeTests
{
    [Fact]
    public async Task UndoingAJoin_AfterAMergeThatTookTheOtherSet_KeepsTheName()
    {
        using var s = await WallProductScene.CreateAsync();
        var (other, _) = await WallProductMergeTests.OtherProductAsync(s, "A", "B", "C");
        await using (var db = s.H.DbContextFactory.CreateDbContext())
        {
            db.CurrentUserId = Guid.Empty;
            var near = await db.Holds.SingleAsync(h => h.Id == s.Holds[1].Id);
            (near.X, near.Y) = (s.Holds[0].X + s.Holds[0].Radius, s.Holds[0].Y);
            await db.SaveChangesAsync();
        }

        var tools = HoldToolSeed.Tools(s.H);
        var joined = await tools.MergeAsync(s.H.WallId, s.Holds[0].Id, s.Holds[1].Id);
        await WallProductQueueTests.Admin(s).MergeProductsAsync(other, s.ProductId, WallProductFields.SetMembers);

        Assert.True((await tools.UndoAsync(s.H.WallId, joined.BatchId)).Reverted);

        var back = await s.HoldAsync(s.Holds[1].Id);
        var named = (await s.SeenOnAsync(s.H.WallId)).SetMembers.SingleOrDefault(m => m.Id == back.SetMemberId);
        Assert.Equal((s.ProductId, "B"), (back.HoldProductId, named?.Name));
    }

    [Fact]
    public async Task UndoingAClearedName_AfterTheProductWasMerged_FindsTheNameInTheMergedOne()
    {
        using var s = await WallProductScene.CreateAsync();
        var (into, a) = await WallProductMergeTests.OtherProductAsync(s, "A", "B");
        var journal = new ChangeJournal();
        var factory = new JournallingDbContextFactory(((TestDbContextFactory)s.H.DbContextFactory).ConnectionString, journal);
        Guid batch;
        using (journal.BeginBatch("clear", ChangeJournalScopeKind.Wall, s.H.WallId))
        {
            await using var db = factory.CreateDbContext();
            db.CurrentUserId = Guid.Empty;
            (await db.Holds.SingleAsync(h => h.Id == s.Holds[0].Id)).SetMemberId = null;
            await db.SaveChangesAsync();
            batch = journal.Current!.BatchId;
        }

        await WallProductQueueTests.Admin(s).MergeProductsAsync(s.ProductId, into);

        Assert.True((await new ChangeJournalReverter(factory, journal).RevertBatchAsync(batch, force: true)).Reverted);

        var back = await s.HoldAsync(s.Holds[0].Id);
        Assert.Equal((into, a), (back.HoldProductId, back.SetMemberId));
    }
}
