// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Tests.HoldScans;

/// <summary>The hold scan tables go onto a database that has data, and leave it as it was.</summary>
public sealed class PostgresHoldScanMigrationTests
{
    [PostgresFact]
    public async Task TheMigration_RunsUpOnADatabaseWithData()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        var id = Guid.NewGuid();
        await using (var db = database.CreateContext())
        {
            var all = db.Database.GetMigrations().ToList();
            var added = all.Single(m => m.EndsWith("_AddHoldScans", StringComparison.Ordinal));
            await db.GetService<IMigrator>().MigrateAsync(all[all.IndexOf(added) - 1]);
            db.Users.Add(new User { Id = id, Identifier = "before@test", DisplayName = "Before" });
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateContext())
        {
            await db.Database.MigrateAsync();
            db.HoldScans.Add(new HoldScan { UserId = id, Id = Guid.NewGuid() });
            await db.SaveChangesAsync();

            Assert.Equal("Before", (await db.Users.SingleAsync(u => u.Id == id)).DisplayName);
            Assert.Single(await db.HoldScans.ToListAsync());
        }
    }
}
