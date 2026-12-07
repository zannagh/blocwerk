// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>A hand edit whose service stamps no user on its context still records who made it.</summary>
public class ChangeJournalActorTests
{
    [Fact]
    public async Task AnAdhocBatch_TakesTheSessionsUser()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 1);
        var factory = new JournallingDbContextFactory(h.DbContextFactory.ConnectionString, new ChangeJournal());
        await using (var db = factory.CreateDbContext())
        {
            db.ActingUser = new ActingUser { Id = h.Owner.Id };
            var hold = await db.Holds.FirstAsync();
            hold.X += 0.01;
            await db.SaveChangesAsync();
        }

        await using var check = h.CreateContext();
        var batch = await check.ChangeJournalBatches.SingleAsync(b => b.Label == "adhoc");
        Assert.Equal(h.Owner.Id.ToString(), batch.Actor);
    }
}
