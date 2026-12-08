// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Migrations;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <see cref="AddWallStyles"/> on a real PostgreSQL with tagged boulders: it only adds a table, so every stored style value
/// stays as it was, and a wall's rows go with the wall.
/// </summary>
[Trait("Db", "Postgres")]
public class PostgresWallStylesMigrationTests
{
    [PostgresFact]
    public async Task Up_LeavesStoredStylesAlone_AndTheNewTableFollowsItsWall()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddWallStyles));
        var user = await PostgresRows.InsertAsync(database.ConnectionString, "Users", ("Identifier", "u@test"), ("DisplayName", "U"));
        var wall = await PostgresRows.InsertAsync(database.ConnectionString, "Walls", ("Name", "W"), ("OwnerId", user));
        foreach (var styles in new[] { 0, 1, 96, 511 })
        {
            await PostgresRows.InsertAsync(
                database.ConnectionString, "Boulders", ("WallId", wall), ("CreatedByUserId", user), ("Name", $"B{styles}"), ("Styles", styles));
        }

        await PostgresMigrationTests.MigrateToAsync(database, nameof(AddWallStyles));

        var stored = await PostgresRows.QueryAsync(
            database.ConnectionString, "SELECT \"Styles\" FROM \"Boulders\" ORDER BY \"Styles\"", r => r.GetInt32(0));
        Assert.Equal([0, 1, 96, 511], stored);

        await PostgresRows.InsertAsync(database.ConnectionString, "WallStyles", ("WallId", wall), ("Name", "Slab"), ("Flag", 65536));
        await PostgresRows.QueryAsync(database.ConnectionString, "DELETE FROM \"Boulders\" RETURNING \"Id\"", r => r.GetGuid(0));
        await PostgresRows.QueryAsync(database.ConnectionString, "DELETE FROM \"Walls\" RETURNING \"Id\"", r => r.GetGuid(0));
        Assert.Empty(await PostgresRows.QueryAsync(database.ConnectionString, "SELECT \"Id\" FROM \"WallStyles\"", r => r.GetGuid(0)));
    }
}
