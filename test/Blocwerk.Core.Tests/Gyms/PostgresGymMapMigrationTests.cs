// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Migrations;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The migration of the gyms' maps, on PostgreSQL.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresGymMapMigrationTests
{
    [PostgresFact]
    public async Task TheMigration_GoesUpOnAFilledDatabase_AndDownAgain_AndTheVersionBeforeStillAddsBoulders()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddGymPlans));
        var connection = database.ConnectionString;
        var user = await PostgresRows.InsertAsync(connection, "Users", ("Identifier", "u@test"), ("DisplayName", "U"));
        var wall = await PostgresRows.InsertAsync(connection, "Walls", ("Name", "W"), ("OwnerId", user));
        await InsertBoulderAsync(connection, wall, user);

        await PostgresMigrationTests.MigrateToAsync(database, nameof(AddGymPlans));

        await InsertBoulderAsync(connection, wall, user);
        Assert.Equal([2L], await PostgresRows.QueryAsync(connection, "SELECT count(*) FROM \"Boulders\" WHERE \"PlanX\" IS NULL AND \"PlanY\" IS NULL", r => r.GetInt64(0)));
        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddGymPlans));
        Assert.Equal([0L], await PostgresRows.QueryAsync(
            connection, "SELECT count(*) FROM information_schema.columns WHERE column_name IN ('PlanX', 'PlanY') OR table_name LIKE 'GymPlan%'", r => r.GetInt64(0)));
        await InsertBoulderAsync(connection, wall, user);
    }

    private static Task<Guid> InsertBoulderAsync(string connection, Guid wall, Guid user) =>
        PostgresRows.InsertAsync(connection, "Boulders", ("WallId", wall), ("Name", "B"), ("CreatedByUserId", user));
}
