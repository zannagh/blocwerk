// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Migrations;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// Before the one-demo-per-wall index, the migration keeps the oldest demo of a wall and detaches the others (no source,
/// no share token), on PostgreSQL through the real migration and on SQLite through the same SQL.
/// </summary>
public sealed class DemoDuplicateMigrationTests
{
    private static readonly DateTimeOffset Day = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task OnSqlite_TheOldestDemoStays_TheOthersAreDetached()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        Guid[] demos;
        await using (var db = h.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync("DROP INDEX \"IX_Walls_DemoSourceWallId\"");
            var walls = new[] { Demo(h, 2), Demo(h, 0), Demo(h, 1) };
            db.Walls.AddRange(walls);
            await db.SaveChangesAsync();
            demos = [.. walls.Select(w => w.Id)];

            await db.Database.ExecuteSqlRawAsync(AddDemoLookOverChoices.DetachDuplicateDemosSql);
        }

        await using var read = h.CreateContext();
        var rows = await read.Walls.IgnoreQueryFilters().Where(w => demos.Contains(w.Id)).ToDictionaryAsync(w => w.Id);
        Assert.Equal(((Guid?)h.WallId, "token-0"), (rows[demos[1]].DemoSourceWallId, rows[demos[1]].ShareToken));
        Assert.All([rows[demos[0]], rows[demos[2]]], w => Assert.Equal(((Guid?)null, (string?)null), (w.DemoSourceWallId, w.ShareToken)));
    }

    [PostgresFact]
    [Trait("Db", "Postgres")]
    public async Task OnPostgres_TheMigration_KeepsTheOldestDemo_AndDetachesTheOthers()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddDemoLookOverChoices));
        var user = await PostgresRows.InsertAsync(database.ConnectionString, "Users", ("Identifier", "u@test"), ("DisplayName", "U"));
        var source = await PostgresRows.InsertAsync(database.ConnectionString, "Walls", ("Name", "Source"), ("OwnerId", user));
        var later = await InsertDemoAsync(database, user, source, 1);
        var oldest = await InsertDemoAsync(database, user, source, 0);

        await PostgresMigrationTests.MigrateToAsync(database, nameof(AddDemoLookOverChoices));

        var rows = (await PostgresRows.QueryAsync(
                database.ConnectionString,
                "SELECT \"Id\", \"DemoSourceWallId\", \"ShareToken\" FROM \"Walls\" WHERE \"IsDemo\"",
                r => (Id: r.GetGuid(0), Source: r.IsDBNull(1) ? (Guid?)null : r.GetGuid(1), Token: r.IsDBNull(2) ? null : r.GetString(2))))
            .ToDictionary(r => r.Id);
        Assert.Equal(((Guid?)source, "token-0"), (rows[oldest].Source, rows[oldest].Token));
        Assert.Equal(((Guid?)null, (string?)null), (rows[later].Source, rows[later].Token));
    }

    private static Wall Demo(WallTestHarness h, int days) => new()
    {
        Name = $"Demo {days}",
        OwnerId = h.Owner.Id,
        IsDemo = true,
        DemoSourceWallId = h.WallId,
        ShareToken = $"token-{days}",
        CreatedAt = Day.AddDays(days),
    };

    private static Task<Guid> InsertDemoAsync(PostgresTestDatabase database, Guid user, Guid source, int days) =>
        PostgresRows.InsertAsync(
            database.ConnectionString,
            "Walls",
            ("Name", $"Demo {days}"),
            ("OwnerId", user),
            ("IsDemo", true),
            ("DemoSourceWallId", source),
            ("ShareToken", $"token-{days}"),
            ("CreatedAt", Day.AddDays(days)));
}
