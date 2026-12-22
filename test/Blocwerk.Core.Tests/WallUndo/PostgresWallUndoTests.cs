// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Migrations;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>The undo and its migration on a real PostgreSQL.</summary>
[Trait("Db", "Postgres")]
public class PostgresWallUndoTests
{
    [PostgresFact]
    public async Task TheMigration_GoesUp_Down_AndUpAgain_AndLeavesTheWallAlone()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddWallUpdateRecords));
        var user = await PostgresRows.InsertAsync(database.ConnectionString, "Users", ("Identifier", "u@test"), ("DisplayName", "U"));
        var wall = await PostgresRows.InsertAsync(database.ConnectionString, "Walls", ("Name", "W"), ("OwnerId", user));
        Assert.False(await HasTableAsync(database));

        await PostgresMigrationTests.MigrateToAsync(database, nameof(AddWallUpdateRecords));
        Assert.True(await HasTableAsync(database));
        await InsertRecordAsync(database, wall);
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => InsertRecordAsync(database, wall));

        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddWallUpdateRecords));
        Assert.False(await HasTableAsync(database));
        Assert.Equal([wall], await WallsAsync(database));

        await PostgresMigrationTests.MigrateToAsync(database, nameof(AddWallUpdateRecords));
        await InsertRecordAsync(database, wall);
        await PostgresRows.QueryAsync(database.ConnectionString, $"DELETE FROM \"Walls\" WHERE \"Id\" = '{wall}' RETURNING 1", r => r.GetInt32(0));
        Assert.Equal([0L], await PostgresRows.QueryAsync(database.ConnectionString, "SELECT count(*) FROM \"WallUpdateRecords\"", r => r.GetInt64(0)));
    }

    [PostgresFact]
    public async Task AnUpdateIsRecordedAndUndone()
    {
        using var s = await UndoScenario.UpdatedAsync(postgres: PostgresTestDatabase.Create());
        var moves = await s.AddBoulderAsync("Moves", s.TwinId);
        var stays = await s.AddBoulderAsync("Stays", s.NewHoldId);

        var preview = await s.UndoAsync();

        Assert.Equal(["Moves"], preview.BouldersEdited);
        Assert.Equal(["Stays"], preview.BouldersKept);
        Assert.Equal([await s.CopyOfAsync(0)], await s.HoldsOfAsync(moves));
        Assert.True((await s.BoulderAsync(stays)).IsHistoric);
        Assert.Equal(new[] { await s.CopyOfAsync(0), await s.CopyOfAsync(1) }.Order(), (await s.HoldsOfAsync(s.Plain)).Order());
        await using var db = s.H.CreateContext();
        Assert.Equal(4, (await db.Walls.SingleAsync(w => w.Id == s.WallId)).CurrentGeneration);
        Assert.Single(await db.HoldLinks.ToListAsync());
    }

    [PostgresFact]
    public async Task TheEarlierModelIsShownAgain_UnderTheOneActiveModelIndex()
    {
        using var s = await UndoScenario.UpdatedAsync(postgres: PostgresTestDatabase.Create());
        var earlier = Model(s.WallId, -30, active: false);
        earlier.RetiredAt = DateTimeOffset.UtcNow;
        await s.EditAsync(db =>
        {
            db.WallGeometryModels.AddRange(earlier, Model(s.WallId, 0, active: true));
            return Task.CompletedTask;
        });

        Assert.Equal(WallUndoModelKind.Earlier, (await s.UndoAsync()).Model);

        await using var check = s.H.CreateContext();
        Assert.Equal(earlier.Id, (await check.WallGeometryModels.SingleAsync(m => m.IsActive)).Id);
    }

    [PostgresFact]
    public async Task TwoServers_TheSecondOneLosesOnTheRecord()
    {
        using var s = await UndoScenario.UpdatedAsync(postgres: PostgresTestDatabase.Create());
        await using var first = s.H.CreateContext();
        await using var second = s.H.CreateContext();
        (await first.WallUpdateRecords.SingleAsync()).UndoneAt = DateTimeOffset.UtcNow;
        (await second.WallUpdateRecords.SingleAsync()).UndoneAt = DateTimeOffset.UtcNow.AddSeconds(1);
        await using var transaction = await first.Database.BeginTransactionAsync();
        await first.SaveChangesAsync();
        var late = second.SaveChangesAsync();
        await transaction.CommitAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => late);
    }

    [PostgresFact]
    public async Task AnOpenEditorIsRefused()
    {
        using var s = await UndoScenario.UpdatedAsync(postgres: PostgresTestDatabase.Create());
        await s.UndoAsync();
        var ex = await Assert.ThrowsAsync<UserFacingException>(() => s.H.BoulderService.ReviseBoulderAsync(s.Plain, [new(s.TwinId)]));
        Assert.Equal(BoulderService.WallChangedMessage, ex.Message);
    }

    [PostgresFact]
    public async Task ASaveDuringAnUndo_Waits_AndIsThenRefused()
    {
        using var s = await UndoScenario.UpdatedAsync(postgres: PostgresTestDatabase.Create());
        await using var undo = s.H.CreateContext();
        await using var transaction = await undo.Database.BeginTransactionAsync();
        await WallVersionLock.TakeAsync(undo, s.WallId, CancellationToken.None);

        var create = Task.Run(() => s.H.BoulderService.CreateBoulderAsync(s.WallId, "Late", null, [new(s.TwinId)]));
        var revise = Task.Run(() => s.H.BoulderService.ReviseBoulderAsync(s.Plain, [new(s.TwinId)], name: "Late"));
        await Task.Delay(1500);
        Assert.False(create.IsCompleted);
        Assert.False(revise.IsCompleted);

        // What an undo does, as far as a save can see it: the cell has a newer panel and the wall a newer version.
        undo.WallPanels.Add(new WallPanel { WallId = s.WallId, Photo = [1], PhotoContentType = "image/jpeg", Generation = 4 });
        (await undo.Walls.SingleAsync(w => w.Id == s.WallId)).CurrentGeneration = 4;
        undo.BoulderHolds.RemoveRange(await undo.BoulderHolds.Where(bh => bh.BoulderId == s.Plain).ToListAsync());
        await undo.SaveChangesAsync();
        await transaction.CommitAsync();

        Assert.Equal(BoulderService.WallChangedMessage, (await Assert.ThrowsAsync<UserFacingException>(() => create)).Message);
        Assert.Equal(BoulderService.WallChangedMessage, (await Assert.ThrowsAsync<UserFacingException>(() => revise)).Message);
    }

    [PostgresFact]
    public async Task AnUndoDuringASave_Waits_AndThenSeesIt()
    {
        using var s = await UndoScenario.UpdatedAsync(postgres: PostgresTestDatabase.Create());
        var preview = await s.PreviewAsync();
        await using var save = s.H.CreateContext();
        await using var transaction = await WallVersionLock.ShareAsync(save, s.WallId);
        save.BoulderHolds.Add(new BoulderHold { BoulderId = s.Plain, HoldId = s.NewHoldId });
        await save.SaveChangesAsync();

        var undo = Task.Run(() => s.Service().UndoAsync(s.WallId, preview.RecordId, preview.Version));
        await Task.Delay(1500);
        Assert.False(undo.IsCompleted);
        await transaction!.CommitAsync();

        Assert.Equal(WallUndoGuard.ChangedMessage, (await Assert.ThrowsAsync<UserFacingException>(() => undo)).Message);
        Assert.Contains(s.NewHoldId, await s.HoldsOfAsync(s.Plain));
    }

    [PostgresFact]
    public async Task TwoSavesAtOnce_DoNotWaitForEachOther()
    {
        using var s = await UndoScenario.UpdatedAsync(postgres: PostgresTestDatabase.Create());
        await using var other = s.H.CreateContext();
        await using var transaction = await WallVersionLock.ShareAsync(other, s.WallId);
        await s.H.BoulderService.CreateBoulderAsync(s.WallId, "Meanwhile", null, [new(s.TwinId)]).WaitAsync(TimeSpan.FromSeconds(20));
    }

    [PostgresFact]
    public async Task ABoulderSavedDuringTheUpdatesSave_NeitherDeadlocks()
    {
        Data.BlocwerkDbContext? save = null;
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? held = null;
        var plain = Guid.Empty;
        var database = PostgresTestDatabase.Create();
        var update = Task.Run(() => UndoScenario.UpdatedAsync(postgres: database, beforeUpdate: async x =>
        {
            save = x.H.CreateContext();
            held = await WallVersionLock.ShareAsync(save, x.WallId);
            plain = x.Plain;
        }));
        while (held is null && !update.IsCompleted)
        {
            await Task.Delay(50);
        }

        // The update's save waits for this transaction (on the wall row, or before the fix on its last statement); then this
        // save writes a boulder the update writes too.
        await WaitForALockWaitAsync(database.ConnectionString, update);
        (await save!.Boulders.SingleAsync(b => b.Id == plain)).Name = "Renamed meanwhile";
        await save.SaveChangesAsync().WaitAsync(TimeSpan.FromSeconds(30));
        await held!.CommitAsync();
        await save.DisposeAsync();

        using var s = await update.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal("Renamed meanwhile", (await s.BoulderAsync(s.Plain)).Name);
        Assert.Equal(3, (await s.BoulderAsync(s.Plain)).Generation);
    }

    [PostgresFact]
    public async Task ArchivingDuringAnUndo_Waits_AndIsKept()
    {
        using var s = await UndoScenario.UpdatedAsync(postgres: PostgresTestDatabase.Create());
        await using var undo = s.H.CreateContext();
        await using var transaction = await undo.Database.BeginTransactionAsync();
        await WallVersionLock.TakeAsync(undo, s.WallId, CancellationToken.None);

        var archive = Task.Run(() => s.H.BoulderService.ArchiveBoulderAsync(s.Frozen));
        await Task.Delay(1500);
        Assert.False(archive.IsCompleted);
        await transaction.CommitAsync();
        await archive;
        Assert.True((await s.BoulderAsync(s.Frozen)).IsArchived);
    }

    /// <summary>On a connection of its own: inside a transaction PostgreSQL keeps the first reading of its statistics. Counts this
    /// test's database only, as tests beside it wait for locks too.</summary>
    private static async Task WaitForALockWaitAsync(string connectionString, Task<UndoScenario> update)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        for (var i = 0; i < 600 && !update.IsCompleted; i++)
        {
            await using var count = new Npgsql.NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'", connection);
            if ((long)(await count.ExecuteScalarAsync())! > 0)
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("The update never waited for the save.");
    }

    private static WallGeometryModel Model(Guid wallId, int days, bool active) => new()
    {
        WallId = wallId, Json = "{}", Source = "test", SchemaVersion = 1, IsActive = active, CreatedAt = DateTimeOffset.UtcNow.AddDays(days),
    };

    private static Task<Guid> InsertRecordAsync(PostgresTestDatabase database, Guid wall) =>
        PostgresRows.InsertAsync(database.ConnectionString, "WallUpdateRecords", ("WallId", wall), ("FromGeneration", 1), ("ToGeneration", 2), ("BeforeJson", "{}"));

    private static async Task<bool> HasTableAsync(PostgresTestDatabase database) =>
        (await PostgresRows.QueryAsync(database.ConnectionString, "SELECT to_regclass('\"WallUpdateRecords\"') IS NOT NULL", r => r.GetBoolean(0))).Single();

    private static Task<List<Guid>> WallsAsync(PostgresTestDatabase database) =>
        PostgresRows.QueryAsync(database.ConnectionString, "SELECT \"Id\" FROM \"Walls\"", r => r.GetGuid(0));
}
