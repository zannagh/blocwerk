// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Migrations;

namespace Blocwerk.Core.Tests;

/// <summary>The migration preserves historical timestamps and leaves unknown time conventions unclassified.</summary>
[Trait("Db", "Postgres")]
public class PostgresAttemptWallClockMigrationTests
{
    [PostgresFact]
    public async Task Up_LeavesOldTapsAndAmbiguousBackdatesUnclassified()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddAttemptTimeIsWallClock));
        var user = await PostgresRows.InsertAsync(database.ConnectionString, "Users", ("Identifier", "u@test"), ("DisplayName", "U"));
        var wall = await PostgresRows.InsertAsync(database.ConnectionString, "Walls", ("Name", "W"), ("OwnerId", user));
        var boulder = await PostgresRows.InsertAsync(database.ConnectionString, "Boulders", ("WallId", wall), ("CreatedByUserId", user), ("Name", "B"));
        var logged = new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero);

        async Task<Guid> AttemptAsync(DateTimeOffset climbed, bool requestId, DateTimeOffset? entryAt)
        {
            var id = await PostgresRows.InsertAsync(
                database.ConnectionString, "Attempts", ("BoulderId", boulder), ("UserId", user), ("Timestamp", climbed), ("ClientRequestId", requestId ? Guid.NewGuid() : null));
            if (entryAt is { } at)
            {
                await PostgresRows.InsertAsync(
                    database.ConnectionString, "ActivityLog", ("WallId", wall), ("BoulderId", boulder), ("UserId", user), ("AttemptId", id), ("Type", (int)ActivityType.AttemptLogged), ("Timestamp", at));
            }

            return id;
        }

        var backdated = await AttemptAsync(logged.AddDays(-9).AddHours(5.5), requestId: false, logged);     // picked: 1 Dec, 23:30
        var pickedAhead = await AttemptAsync(logged.AddHours(1), requestId: false, logged);                 // an untouched picker east of UTC
        var tap = await AttemptAsync(logged.AddSeconds(-2), requestId: true, logged);
        var oldTap = await AttemptAsync(logged.AddSeconds(-2), requestId: false, logged);                   // before taps carried a request id
        var offlineTap = await AttemptAsync(logged.AddHours(-7), requestId: true, logged);                  // delivered hours later
        var unlinked = await AttemptAsync(logged.AddDays(-30), requestId: false, entryAt: null);            // no logged time to compare

        await PostgresMigrationTests.MigrateToAsync(database, nameof(AddAttemptTimeIsWallClock));

        var migrated = (await PostgresRows.QueryAsync(
            database.ConnectionString,
            "SELECT \"Id\", \"Timestamp\", \"TimeIsWallClock\" FROM \"Attempts\"",
            r => (Id: r.GetGuid(0), Timestamp: r.GetFieldValue<DateTimeOffset>(1), Convention: r.IsDBNull(2) ? (bool?)null : r.GetBoolean(2))))
            .ToDictionary(r => r.Id);

        Assert.All(new[] { backdated, pickedAhead, tap, oldTap, offlineTap, unlinked }, id => Assert.Null(migrated[id].Convention));
        Assert.Equal(logged.AddDays(-9).AddHours(5.5), migrated[backdated].Timestamp);
        Assert.Equal(logged.AddHours(-7), migrated[offlineTap].Timestamp);
    }
}
