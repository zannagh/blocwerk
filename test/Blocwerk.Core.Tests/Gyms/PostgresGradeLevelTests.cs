// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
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
