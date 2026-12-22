// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Migrations;

namespace Blocwerk.Core.Tests;

/// <summary>The migration writes once from when on guests read comments: the moment it runs.</summary>
[Trait("Db", "Postgres")]
public class PostgresGuestContentStartMigrationTests
{
    [PostgresFact]
    public async Task Up_StoresTheMomentItRan()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddGuestContentStart));
        var before = DateTimeOffset.UtcNow.AddMinutes(-1);
        await PostgresMigrationTests.MigrateToAsync(database, nameof(AddGuestContentStart));

        var rows = await PostgresRows.QueryAsync(
            database.ConnectionString, "SELECT \"Id\", \"CommentsFrom\" FROM \"GuestContentStarts\"", r => (Id: r.GetInt32(0), From: r.GetFieldValue<DateTimeOffset>(1)));

        var row = Assert.Single(rows);
        Assert.Equal(1, row.Id);
        Assert.InRange(row.From, before, DateTimeOffset.UtcNow.AddMinutes(1));
    }
}
