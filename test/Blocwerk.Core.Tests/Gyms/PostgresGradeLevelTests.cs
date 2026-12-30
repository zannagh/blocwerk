// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Migrations;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A change of a gym's table and a grade set at the same moment, on a server that lets two write at once.</summary>
public sealed class PostgresGradeLevelTests
{
    [PostgresFact]
    public async Task ATableChange_WaitsForAGradeBeingSet_AndDoesNotOverwriteIt()
    {
        var database = PostgresTestDatabase.Create();
        using var h = new WallTestHarness(database);
        var (w, table, rows, seen) = await OnAsync(h);
        await using var editor = h.CreateContext();
        await using var transaction = await editor.Database.BeginTransactionAsync();
        await GradeVoteQuery.LockBoulderAsync(editor, w.BoulderId);
        await editor.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Grade, "7A").SetProperty(b => b.GradeIsExact, true));

        var save = table.SaveAsync(w.GymId, rows, seen);
        await PostgresLockWait.UntilAsync(database.ConnectionString, save);
        Assert.False(save.IsCompleted);
        await transaction.CommitAsync();

        Assert.Empty(await save);
        Assert.Equal("7A", (await GradeLevelKit.BoulderAsync(h, w.BoulderId)).Grade);
    }

    [PostgresFact]
    public async Task AnEdit_ReadsTheGradeAfterWaiting_SoPickingTheOldOneIsAChange()
    {
        var database = PostgresTestDatabase.Create();
        using var h = new WallTestHarness(database);
        var (w, _, _, _) = await OnAsync(h);
        await using var mover = h.CreateContext();
        await using var transaction = await mover.Database.BeginTransactionAsync();
        await GradeVoteQuery.LockBoulderAsync(mover, w.BoulderId);
        await mover.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.Grade, "6B+"));

        var edit = SectionBoulderServiceTests.BouldersAs(h, w.Moderator).EditAsync(w.BoulderId, new SectionBoulderInput("6B", SectionColors.Keys[0]));
        await PostgresLockWait.UntilAsync(database.ConnectionString, edit);
        await transaction.CommitAsync();
        await edit;

        var after = await GradeLevelKit.BoulderAsync(h, w.BoulderId);
        Assert.Equal(("6B", true), (after.Grade, after.GradeIsExact));
    }

    [PostgresFact]
    public async Task ATableChange_GoesThrough_WhenAVoteIsDeletedMeanwhile()
    {
        var database = PostgresTestDatabase.Create();
        using var h = new WallTestHarness(database);
        var (w, table, rows, _) = await OnAsync(h);
        await using (var db = h.CreateContext())
        {
            db.GradeVotes.Add(new GradeVote { BoulderId = w.BoulderId, UserId = w.Owner.Id, Grade = "6C", Against = "6B" });
            await db.SaveChangesAsync();
        }

        var seen = (await table.GetAsync(w.GymId)).Stamp;
        await using var deleter = h.CreateContext();
        await using var transaction = await deleter.Database.BeginTransactionAsync();
        await deleter.GradeVotes.IgnoreQueryFilters().Where(v => v.BoulderId == w.BoulderId).ExecuteDeleteAsync();

        var save = table.SaveAsync(w.GymId, rows, seen);
        await PostgresLockWait.UntilAsync(database.ConnectionString, save);
        await transaction.CommitAsync();

        Assert.Single(await save);
    }

    [PostgresFact]
    public async Task ABoulderAddedDuringASwitchOn_GetsALevel()
    {
        var database = PostgresTestDatabase.Create();
        using var h = new WallTestHarness(database);
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.LevelsAs(h, w.Moderator).SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        await using var switching = h.CreateContext();
        await using var transaction = await switching.Database.BeginTransactionAsync();
        await switching.Gyms.IgnoreQueryFilters().Where(g => g.Id == w.GymId)
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.UsesGradeLevels, true));

        var add = SectionBoulderServiceTests.BouldersAs(h, w.Moderator).AddAsync(w.SectionId, new SectionBoulderInput("6B", "red"));
        await PostgresLockWait.UntilAsync(database.ConnectionString, add);
        await transaction.CommitAsync();

        Assert.NotNull((await GradeLevelKit.BoulderAsync(h, (await add).Id)).GradeLevelId);
    }

    [PostgresFact]
    public async Task AVoteForALevel_WaitsForAChangeOfTheTable_AndIsWorthTheNewOne()
    {
        var database = PostgresTestDatabase.Create();
        using var h = new WallTestHarness(database);
        var (w, _, rows, _) = await OnAsync(h);
        var climber = await LevelVoteKit.ClimberAsync(h, w.BoulderId, "climber");
        var seven = rows[6].Id!.Value;
        await using var saving = h.CreateContext();
        await using var transaction = await saving.Database.BeginTransactionAsync();
        await GradeVoteQuery.LockBoulderAsync(saving, w.BoulderId);
        await saving.GymGradeLevels.Where(l => l.Id == seven).ExecuteUpdateAsync(s => s.SetProperty(l => l.CountsAs, "7A+"));

        var vote = GymSectionGradeTests.As(h, climber).CastLevelAsync(w.BoulderId, 1, seven, seen: null);
        await PostgresLockWait.UntilAsync(database.ConnectionString, vote);
        Assert.False(vote.IsCompleted);
        await transaction.CommitAsync();

        Assert.Equal(("7A+", "6B"), ((await vote).Grade, (await vote).Against));
    }

    [PostgresFact]
    public async Task ATableChange_MovesVotesAndDisputesAlong_AndAVotedLevelGoesOnlyWithItsGym()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (w, table, rows, _) = await OnAsync(h);
        var climber = await LevelVoteKit.ClimberAsync(h, w.BoulderId, "climber");
        await GymSectionGradeTests.As(h, climber).CastLevelAsync(w.BoulderId, 1, rows[6].Id!.Value, seen: null);

        await table.SaveNowAsync(w.GymId, rows.Where(r => r.Name != "7").ToList());

        var vote = Assert.Single(await LevelVoteKit.VotesAsync(h, w.BoulderId));
        Assert.Equal((rows[6].Id, "7A", "6B+"), (vote.LevelId, vote.Grade, vote.Against));
        Assert.Contains((await table.GetAsync(w.GymId)).Levels, l => l.Id == vote.LevelId && l.IsRetired);
        await using var db = h.CreateContext();
        Assert.Null((await db.GradeDiscussions.IgnoreQueryFilters().SingleAsync()).ResolvedAt);

        // The database lets a level go when its gym does, and keeps the vote.
        await db.GymGradeLevels.Where(l => l.GymId == w.GymId).ExecuteDeleteAsync();
        Assert.Null(Assert.Single(await LevelVoteKit.VotesAsync(h, w.BoulderId)).LevelId);
    }

    [PostgresFact]
    public async Task VotesFromBeforeTheLevels_StayVotesByGrade()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddGradeVoteLevels));
        var user = await PostgresRows.InsertAsync(database.ConnectionString, "Users", ("Identifier", "u@test"), ("DisplayName", "U"));
        var wall = await PostgresRows.InsertAsync(database.ConnectionString, "Walls", ("Name", "W"), ("OwnerId", user));
        var boulder = await PostgresRows.InsertAsync(
            database.ConnectionString, "Boulders", ("Name", "B"), ("WallId", wall), ("CreatedByUserId", user), ("Grade", "6A"));
        await PostgresRows.InsertAsync(
            database.ConnectionString, "GradeVotes", ("BoulderId", boulder), ("UserId", user), ("Grade", "6B"), ("Against", "6A"), ("Lap", 1));

        await PostgresMigrationTests.MigrateToAsync(database, nameof(AddGradeVoteLevels));

        var votes = await PostgresRows.QueryAsync(
            database.ConnectionString, "SELECT \"Grade\", \"LevelId\" IS NULL FROM \"GradeVotes\"", r => (r.GetString(0), r.GetBoolean(1)));
        Assert.Equal([("6B", true)], votes);
    }

    // The world's boulder rough at 6B, and a table that would move it to 6B+.
    private static async Task<(SectionWorld World, GymGradeLevelService Table, List<GradeLevelRow> Rows, string Seen)> OnAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6B");
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        await table.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        await table.SwitchOnNowAsync(w.GymId, false);
        var rows = await GradeLevelKit.RowsAsync(table, w.GymId);
        rows[4] = rows[4] with { CountsAs = "6B+" };
        return (w, table, rows, (await table.GetAsync(w.GymId)).Stamp);
    }
}
