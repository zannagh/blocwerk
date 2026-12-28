// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>On a real PostgreSQL: a boulder added, archived, edited or reset while a map that removes its section is published.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresGymMapRemovalTests
{
    [PostgresFact]
    public async Task ABoulderStillBeingAdded_IsWaitedFor_AndMovedAlong()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (w, slab, revision) = await DraftAsync(h);
        await using var adding = h.CreateContext();
        await using var held = await adding.Database.BeginTransactionAsync();
        adding.Boulders.Add(new Boulder { WallId = w.SectionId, Name = "Late", CreatedByUserId = w.Owner.Id });
        await adding.SaveChangesAsync();

        var publish = GymMapKit.MapsAs(h, w.Moderator).PublishAsync(w.GymId, revision);
        await WaitUntilBlockedAsync(h, publish);
        await held.CommitAsync();
        await publish;

        await using var db = h.CreateContext();
        Assert.Equal([slab, slab], await db.Boulders.IgnoreQueryFilters().Select(b => b.WallId).ToListAsync());
    }

    [PostgresFact]
    public async Task ABoulderAddedDuringAPublish_IsRefused_NotLeftInTheClosedSection()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (w, _, revision) = await DraftAsync(h);
        await using var blocker = h.CreateContext();
        await using var held = await HoldPublisherAsync(blocker, w);
        var publish = GymMapKit.MapsAs(h, w.Moderator).PublishAsync(w.GymId, revision);
        await WaitUntilBlockedAsync(h, publish);

        var add = SectionBoulderServiceTests.BouldersAs(h, w.Owner).AddAsync(w.SectionId, new SectionBoulderInput("6A", SectionColors.Keys[0], "Late"));
        await StillWaitingAsync(add);
        await held.CommitAsync();
        await publish;

        var refused = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => add);
        Assert.Equal(SectionBoulderService.NotAllowed, refused.Message);
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.Boulders.IgnoreQueryFilters().CountAsync());
    }

    [PostgresFact]
    public async Task ABoulderArchivedOrResetDuringAPublish_IsNotTouchedTwice()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (w, slab, revision) = await DraftAsync(h);
        await using var blocker = h.CreateContext();
        await using var held = await HoldPublisherAsync(blocker, w);
        var publish = GymMapKit.MapsAs(h, w.Moderator).PublishAsync(w.GymId, revision);

        // Not a pause: the publish holds the gym only once the database says it waits for the publisher's row.
        await WaitUntilBlockedAsync(h, publish);

        var reset = SectionBoulderServiceTests.BouldersAs(h, w.Owner).ResetAsync(w.SectionId);
        var archive = SectionBoulderServiceTests.BouldersAs(h, w.Owner).ArchiveAsync(w.BoulderId);
        await StillWaitingAsync(reset);
        await held.CommitAsync();
        await publish;

        // The reset finds nothing left; the archive was asked about the section the boulder left.
        Assert.Equal(0, await reset);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => archive);
        await using var db = h.CreateContext();
        var boulder = await db.Boulders.IgnoreQueryFilters().SingleAsync();
        Assert.Equal((slab, false), (boulder.WallId, boulder.IsArchived));
    }

    // PostgreSQL has a missing day first when it sorts the latest first, SQLite has it last.
    [PostgresFact]
    public async Task OnTheMap_TheLatestSetComesFirst_AndWhatHasNoDayLast()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            db.Boulders.Add(new Boulder { WallId = w.SectionId, Name = "Old", CreatedByUserId = w.Owner.Id, SetOn = today.AddDays(-9) });
            db.Boulders.Add(new Boulder { WallId = w.SectionId, Name = "New", CreatedByUserId = w.Owner.Id, SetOn = today });
            await db.SaveChangesAsync();
        }

        var shown = await SectionBoulderServiceTests.BouldersAs(h, w.Owner).OnMapAsync(w.GymId);

        Assert.Equal(["New", "Old", "Red one"], shown.Select(b => b.Name));
    }

    private static async Task<(SectionWorld World, Guid Slab, int Revision)> DraftAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        var slab = (await SectionKit.SectionsAs(h, w.Owner).AddAsync(w.GymId, "Slab")).Id;
        var map = GymMapKit.Map(GymMapKit.Section(slab)) with { Removed = [new(w.SectionId, slab)] };
        return (w, slab, (await GymMapKit.MapsAs(h, w.Owner).SaveDraftAsync(w.GymId, map, 0)).Revision);
    }

    // The publisher's row: the publish stops at its first line in the log, with everything it locks held.
    private static async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> HoldPublisherAsync(
        Data.BlocwerkDbContext blocker, SectionWorld w)
    {
        var held = await blocker.Database.BeginTransactionAsync();
        await blocker.Database.ExecuteSqlRawAsync("SELECT 1 FROM \"Users\" WHERE \"Id\" = {0} FOR UPDATE", w.Moderator.Id);
        return held;
    }

    private static async Task WaitUntilBlockedAsync(WallTestHarness h, Task task)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < until)
        {
            if (task.IsCompleted)
            {
                await task;
                Assert.Fail("It did not wait.");
            }

            await using var db = h.CreateContext();
            var blocked = await db.Database.SqlQueryRaw<int>(
                "SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'").SingleAsync();
            if (blocked > 0)
            {
                return;
            }

            await Task.Delay(25);
        }

        Assert.Fail("It never waited for the publisher's row.");
    }

    private static async Task StillWaitingAsync(Task task)
    {
        if (await Task.WhenAny(task, Task.Delay(1500)) == task)
        {
            await task;
            Assert.Fail("It did not wait.");
        }
    }
}
