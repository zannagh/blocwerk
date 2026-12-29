// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms.Levels;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A change of a gym's table and a grade set at the same moment, on a server that lets two write at once.</summary>
public sealed class PostgresGradeLevelTests
{
    [PostgresFact]
    public async Task ATableChange_WaitsForAGradeBeingSet_AndDoesNotOverwriteIt()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6B");
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        await table.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        await table.SwitchOnNowAsync(w.GymId, false);
        var rows = await GradeLevelKit.RowsAsync(table, w.GymId);
        rows[4] = rows[4] with { CountsAs = "6B+" };
        var seen = (await table.GetAsync(w.GymId)).Stamp;
        await using var editor = h.CreateContext();
        await using var transaction = await editor.Database.BeginTransactionAsync();
        await GradeVoteQuery.LockBoulderAsync(editor, w.BoulderId);
        await editor.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Grade, "7A").SetProperty(b => b.GradeIsExact, true));

        var save = table.SaveAsync(w.GymId, rows, seen);
        Assert.NotSame(save, await Task.WhenAny(save, Task.Delay(TimeSpan.FromSeconds(1))));
        await transaction.CommitAsync();

        Assert.Empty(await save);
        Assert.Equal("7A", (await GradeLevelKit.BoulderAsync(h, w.BoulderId)).Grade);
    }
}
