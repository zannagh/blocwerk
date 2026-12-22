// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Sessions by grade on a real PostgreSQL built by the migrations: the two checks, and the queries the database translates.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresGradeSessionTests
{
    [PostgresFact]
    public async Task TheMigratedChecks_AllowNoPlace_AndRefuseBothPlacesAndAGymOnAClimbWithoutOne()
    {
        using var w = await SessionHistoryWorld.CreateAsync(PostgresTestDatabase.Create());
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var owner = w.Harness.Owner.Id;

        await using (var db = w.Harness.CreateContext())
        {
            db.ClimbingSessions.Add(new ClimbingSession { UserId = owner, WallId = w.Harness.WallId, GymId = gymId });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        await using (var db = w.Harness.CreateContext())
        {
            db.GymAscents.Add(new GymAscent { UserId = owner, GymId = gymId, WithoutGym = true, Grade = "6A", Type = AttemptType.Send });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        await using var allowed = w.Harness.CreateContext();
        allowed.ClimbingSessions.Add(new ClimbingSession { UserId = owner });
        Assert.Equal(1, await allowed.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task GoingBack_DropsTheSessionsInNoPlace_AndKeepsTheOthersAndEveryClimb()
    {
        using var w = await SessionHistoryWorld.CreateAsync(PostgresTestDatabase.Create());
        var past = await w.Sessions.AddPastSessionAsync(null, SessionHistoryWorld.Evening.AddHours(-3), 90);
        var climb = await GymKit.AscentsAs(w.Harness, w.Harness.Owner).LogAsync(null, "6B", AttemptType.Send, sessionId: past.Id);
        var onWall = await w.StartAsync();

        await using var db = w.Harness.CreateContext();
        var all = db.Database.GetMigrations().ToList();
        await db.GetService<IMigrator>().MigrateAsync(all[all.FindIndex(m => m.EndsWith("_SessionsByGrade", StringComparison.Ordinal)) - 1]);

        Assert.Equal([onWall.Id], await db.Database.SqlQuery<Guid>($"SELECT \"Id\" AS \"Value\" FROM \"ClimbingSessions\"").ToListAsync());
        Assert.Equal([climb.Id], await db.Database.SqlQuery<Guid>($"SELECT \"Id\" AS \"Value\" FROM \"GymAscents\"").ToListAsync());
    }

    [PostgresFact]
    public async Task ALiveSessionInNoPlace_AndAPastOneWithItsClimb_WorkOnPostgres()
    {
        using var w = await SessionHistoryWorld.CreateAsync(PostgresTestDatabase.Create());
        var ascents = GymKit.AscentsAs(w.Harness, w.Harness.Owner);
        var key = Guid.NewGuid();

        // An offset other than zero: the store takes UTC only.
        var start = new DateTimeOffset(2026, 3, 10, 16, 0, 0, TimeSpan.FromHours(1));
        var past = await w.Sessions.AddPastSessionAsync(null, start, 90, key);
        var climb = await ascents.LogAsync(null, "6B", AttemptType.Send, sessionId: past.Id);
        var live = await w.Sessions.StartGradeSessionAsync();
        var last = w.After(TimeSpan.FromHours(3));
        await ascents.LogAsync(null, "6B", AttemptType.Send, last);
        w.After(TimeSpan.FromHours(3));

        Assert.Equal(past.Id, (await w.Sessions.AddPastSessionAsync(null, start, 90, key)).Id);
        Assert.Equal((start, past.ActivityId), (climb.LoggedAt, climb.ActivityId));
        Assert.Equal(live.Id, (await w.Sessions.GetActiveSessionAsync())!.Id);
        Assert.Equal(2, (await ascents.ListWithoutGymAsync(0, 20)).Ascents.Count);
        w.After(TimeSpan.FromHours(2));
        Assert.Null(await w.Sessions.GetActiveSessionAsync());
    }
}
