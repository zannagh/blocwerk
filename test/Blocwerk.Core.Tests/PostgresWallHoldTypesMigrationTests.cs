// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Migrations;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <see cref="AddWallHoldTypes"/> on a real PostgreSQL with boulders that have hold types: it only adds a table, so every
/// stored value stays as it was, and a wall's rows go with the wall.
/// </summary>
[Trait("Db", "Postgres")]
public class PostgresWallHoldTypesMigrationTests
{
    [PostgresFact]
    public async Task Up_LeavesStoredHoldTypesAlone_AndTheNewTableFollowsItsWall()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddWallHoldTypes));
        var user = await PostgresRows.InsertAsync(database.ConnectionString, "Users", ("Identifier", "u@test"), ("DisplayName", "U"));
        var wall = await PostgresRows.InsertAsync(database.ConnectionString, "Walls", ("Name", "W"), ("OwnerId", user));
        foreach (var types in new[] { 0, 2, 34, 127 })
        {
            await PostgresRows.InsertAsync(
                database.ConnectionString, "Boulders", ("WallId", wall), ("CreatedByUserId", user), ("Name", $"B{types}"), ("HoldTypes", types));
        }

        await PostgresMigrationTests.MigrateToAsync(database, nameof(AddWallHoldTypes));

        var stored = await PostgresRows.QueryAsync(
            database.ConnectionString, "SELECT \"HoldTypes\" FROM \"Boulders\" ORDER BY \"HoldTypes\"", r => r.GetInt32(0));
        Assert.Equal([0, 2, 34, 127], stored);

        await PostgresRows.InsertAsync(database.ConnectionString, "WallHoldTypes", ("WallId", wall), ("Name", "Mono"), ("Flag", 65536));
        await PostgresRows.QueryAsync(database.ConnectionString, "DELETE FROM \"Boulders\" RETURNING \"Id\"", r => r.GetGuid(0));
        await PostgresRows.QueryAsync(database.ConnectionString, "DELETE FROM \"Walls\" RETURNING \"Id\"", r => r.GetGuid(0));
        Assert.Empty(await PostgresRows.QueryAsync(database.ConnectionString, "SELECT \"Id\" FROM \"WallHoldTypes\"", r => r.GetGuid(0)));
    }
}
