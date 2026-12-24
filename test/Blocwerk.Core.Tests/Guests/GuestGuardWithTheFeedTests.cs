// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Guests;

/// <summary>
/// The guests' guard as it runs in the app, where the feed and the change journal add rows of their own to the same save. What a
/// guest may do has to pass with those beside it.
/// </summary>
public sealed class GuestGuardWithTheFeedTests
{
    // Each of the four rows is written here. The feed's needs its place in GuestWriteExemptions; the journal's three are in
    // WallLessEntities as well, and refuse the save once neither list names them.
    [Fact]
    public async Task WhatAGuestMayDo_PassesWithTheRowsOfTheFeedAndTheJournalBesideIt()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        var own = await VisitFixture.SeedOtherWallAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == own).ExecuteUpdateAsync(u => u.SetProperty(w => w.OwnerId, s.Guest.Id));
        }

        // A wall of their own: the journal's rows name no wall, and the guard refuses what it cannot place.
        await using (var db = AsInTheApp(h, s.Guest.Id))
        {
            (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == own)).Photo = [1, 2, 3, 4];
            await db.SaveChangesAsync();
            Assert.True(await db.Set<ChangeJournalBatch>().AnyAsync() && await db.Set<ChangeJournalEntry>().AnyAsync() && await db.Set<JournalBlob>().AnyAsync());
        }

        // Leaving the wall they are a guest of: the feed's row is about that very wall.
        await using (var db = AsInTheApp(h, s.Guest.Id))
        {
            db.WallMembers.Remove(await db.WallMembers.IgnoreQueryFilters().SingleAsync(m => m.WallId == h.WallId && m.UserId == s.Guest.Id));
            await db.SaveChangesAsync();
            Assert.True(await db.WallChanges.AnyAsync(c => c.WallId == h.WallId));
        }
    }

    private static BlocwerkDbContext AsInTheApp(WallTestHarness h, Guid userId)
    {
        var db = TestDb.Create(h.DbContextFactory.ConnectionString, new ChangeJournalInterceptor(new ChangeJournal()), StructureFeedKit.Interceptor());
        db.CurrentUserId = userId;
        return db;
    }
}
