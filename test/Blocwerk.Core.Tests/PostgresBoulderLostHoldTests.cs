// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Migrations;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>Boulders.LostHold</c> on a real database: a server from before can go on writing, and the fill reads out of the
/// change journal, as the services wrote it, which retired boulders have lost a hold.
/// </summary>
[Trait("Db", "Postgres")]
public sealed class PostgresBoulderLostHoldTests
{
    private const string Rows = "SELECT \"Id\", \"LostHold\", (to_jsonb(b) - 'LostHold')::text FROM \"Boulders\" b ORDER BY \"Id\"";

    [PostgresFact]
    public async Task AServerThatDoesNotKnowTheColumn_StillAddsBoulders()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        await PostgresMigrationTests.MigrateToAsync(database, null);
        var user = await PostgresRows.InsertAsync(database.ConnectionString, "Users", ("Identifier", "u@test"), ("DisplayName", "U"));
        var wall = await PostgresRows.InsertAsync(database.ConnectionString, "Walls", ("Name", "W"), ("OwnerId", user));

        // Only required columns without a default are filled in, so this one is left out.
        await PostgresRows.InsertAsync(database.ConnectionString, "Boulders", ("WallId", wall), ("CreatedByUserId", user), ("Name", "B"));

        Assert.Equal([false], await PostgresRows.QueryAsync(database.ConnectionString, "SELECT \"LostHold\" FROM \"Boulders\"", r => r.GetBoolean(0)));
    }

    /// <summary>The fill waits for the journal here; the boulders can be read and written all the while.</summary>
    [PostgresFact]
    public async Task WhileTheFillRuns_TheBouldersAreNotLocked()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddBoulderLostHold));
        await using var holder = new NpgsqlConnection(database.ConnectionString);
        await holder.OpenAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await RunAsync(holder, "LOCK TABLE \"ChangeJournalEntries\" IN ACCESS EXCLUSIVE MODE");

        var migration = PostgresMigrationTests.MigrateToAsync(database, nameof(FillBoulderLostHold));
        for (var i = 0; (await PostgresRows.QueryAsync(database.ConnectionString, Waiting, r => r.GetInt64(0)))[0] == 0; i++)
        {
            Assert.False(migration.IsCompleted);
            Assert.True(i < 300, "The fill never reached the journal.");
            await Task.Delay(100);
        }

        await using (var other = new NpgsqlConnection(database.ConnectionString))
        {
            await other.OpenAsync();
            await RunAsync(other, "SET lock_timeout = '2s'; UPDATE \"Boulders\" SET \"LostHold\" = FALSE");
        }

        await transaction.CommitAsync();
        await migration;
    }

    [PostgresFact]
    public async Task TheFill_FindsTheBouldersThatLostAHold_AndChangesNothingElse_AlsoWhenRunAgain()
    {
        using var database = PostgresTestDatabase.Create();
        using var h = new WallTestHarness(database);
        var holds = await h.SeedWallAsync(holdCount: 18);
        var walls = Walls(h);
        var boulders = new Dictionary<string, Guid>();
        async Task<(Guid A, Guid B)> AddAsync(string name)
        {
            var (a, b) = (holds[boulders.Count * 2].Id, holds[(boulders.Count * 2) + 1].Id);
            boulders[name] = await AddBoulderAsync(h, name, a, b);
            return (a, b);
        }

        await AddAsync("in use");
        await walls.DeleteHoldAsync((await AddAsync("deleted")).B);
        await MoveAsync(walls, (await AddAsync("moved")).A);

        var both = await AddAsync("moved, deleted");
        await MoveAsync(walls, both.A);
        await walls.DeleteHoldAsync(both.B);

        // Historic already when its hold went: such a batch does not say that it retired the boulder.
        var confirmed = await AddAsync("moved, panel confirmed");
        await MoveAsync(walls, confirmed.A);
        await ConfirmPanelAsync(h, confirmed.B);
        var updated = await AddAsync("moved, wall updated");
        await MoveAsync(walls, updated.A);
        await DeleteInUpdateAsync(h, updated.B);

        // Lost a hold, was set again on what is there, and was then retired by a moved hold: whole.
        var revised = await AddAsync("revised");
        await walls.DeleteHoldAsync(revised.B);
        await new BoulderService(Journalled(h, new ChangeJournal()), h.CurrentUser, h.ActivityLog, NullLogger<BoulderService>.Instance)
            .ReviseBoulderAsync(boulders["revised"], [new BoulderHoldInput(revised.A, HoldType.Normal, HoldUsage.HandAndFoot)]);
        await MoveAsync(walls, revised.A);

        // Two of its holds were made one: a hold is gone, but the boulder lost none.
        var merged = await AddAsync("merged");
        await MoveAsync(walls, merged.A);
        await MergeAsync(h, merged.A, merged.B);

        // The deleted hold was brought back since.
        var back = await AddAsync("back");
        await walls.DeleteHoldAsync(back.B);
        await using (var db = h.CreateContext())
        {
            db.Holds.Add(new Hold { Id = back.B, WallId = h.WallId, X = 0.5, Y = 0.5, Radius = 0.02 });
            await db.SaveChangesAsync();
        }

        // As before the migration: nothing filled in.
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await RunAsync(connection, "UPDATE \"Boulders\" SET \"LostHold\" = FALSE");
        var before = await ReadAsync(database);
        Assert.Equal(8, before.Count(r => r.Others.Contains("\"IsHistoric\": true", StringComparison.Ordinal)));

        var first = await RunAsync(connection, FillBoulderLostHold.Sql);
        var filled = await ReadAsync(database);
        var second = await RunAsync(connection, FillBoulderLostHold.Sql);

        Assert.Equal((4, 0), (first, second));
        Assert.Equal(
            ["deleted", "moved, deleted", "moved, panel confirmed", "moved, wall updated"],
            boulders.Where(b => filled.Single(r => r.Id == b.Value).Lost).Select(b => b.Key).Order());
        Assert.Equal(before.Select(r => r.Others), filled.Select(r => r.Others));
        Assert.Equal(filled, await ReadAsync(database));
    }

    private const string Waiting =
        "SELECT count(*) FROM pg_locks l JOIN pg_class c ON c.oid = l.relation WHERE NOT l.granted AND c.relname = 'ChangeJournalEntries' AND l.database = (SELECT oid FROM pg_database WHERE datname = current_database())";

    private static JournallingDbContextFactory Journalled(WallTestHarness h, ChangeJournal journal) => new(h.DbContextFactory.ConnectionString, journal);

    private static WallService Walls(WallTestHarness h)
    {
        var journal = new ChangeJournal();
        return new WallService(
            Journalled(h, journal), h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance, changeJournal: journal);
    }

    private static Task MoveAsync(WallService walls, Guid hold) => walls.UpdateHoldAsync(hold, new HoldEdit { X = 0.55, Y = 0.45, Radius = 0.02 });

    private static async Task<Guid> AddBoulderAsync(WallTestHarness h, string name, params Guid[] holds)
    {
        await using var db = h.CreateContext();
        Boulder boulder = new() { WallId = h.WallId, Name = name, CreatedByUserId = h.Owner.Id };
        db.Boulders.Add(boulder);
        db.BoulderHolds.AddRange(holds.Select(id => new BoulderHold { BoulderId = boulder.Id, HoldId = id }));
        await db.SaveChangesAsync();
        return boulder.Id;
    }

    /// <summary>A new panel's photo goes live, and the hold of the photo beside it is said to be gone.</summary>
    private static async Task ConfirmPanelAsync(WallTestHarness h, Guid removed)
    {
        WallPanel staged = new() { WallId = h.WallId, Col = 1, StagedPhoto = [1], StagedPhotoContentType = "image/jpeg" };
        await using (var db = h.CreateContext())
        {
            db.WallPanels.Add(staged);
            await db.SaveChangesAsync();
        }

        var journal = new ChangeJournal();
        var panels = new WallPanelService(
            Journalled(h, journal), h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance, changeJournal: journal);
        await panels.ConfirmPanelAsync(h.WallId, staged.Id, [], [removed]);
    }

    /// <summary>What a wall update does with a neighbour's hold that is said to be gone, in the update's batch.</summary>
    private static async Task DeleteInUpdateAsync(WallTestHarness h, Guid removed)
    {
        var journal = new ChangeJournal();
        await using var db = Journalled(h, journal).CreateDbContext();
        await HoldDeletion.PrepareHoldForDeleteAsync(db, removed, clearNeedsReview: true);
        db.Holds.Remove(await db.Holds.SingleAsync(x => x.Id == removed));
        using (journal.BeginBatch(ChangeJournal.WallUpdateBatchLabel, ChangeJournalScopeKind.Wall, h.WallId))
        {
            await db.SaveChangesAsync();
        }
    }

    /// <summary>What a merge leaves in the journal: the boulder is taken off the hold that goes, in the batch that deletes it.</summary>
    private static async Task MergeAsync(WallTestHarness h, Guid kept, Guid removed)
    {
        var journal = new ChangeJournal();
        await using var db = Journalled(h, journal).CreateDbContext();
        db.BoulderHolds.RemoveRange(await db.BoulderHolds.Where(bh => bh.HoldId == removed).ToListAsync());
        db.Holds.Remove(await db.Holds.SingleAsync(x => x.Id == removed));
        using (journal.BeginBatch(HoldMergeSplitService.MergeBatchLabel, ChangeJournalScopeKind.Wall, h.WallId))
        {
            await db.SaveChangesAsync();
        }

        Assert.True(await db.BoulderHolds.AnyAsync(bh => bh.HoldId == kept));
    }

    private static Task<List<(Guid Id, bool Lost, string Others)>> ReadAsync(PostgresTestDatabase database) =>
        PostgresRows.QueryAsync(database.ConnectionString, Rows, r => (r.GetGuid(0), r.GetBoolean(1), r.GetString(2)));

    private static async Task<int> RunAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteNonQueryAsync();
    }
}
