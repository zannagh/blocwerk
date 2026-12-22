// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Migrations;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>Votes on a real PostgreSQL: the old proposals moved over, and a vote and a decision at the same moment.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresGradeVoteTests
{
    [PostgresFact]
    public async Task AVoteWaitsForARunningDecision_AndIsRefusedWhenItMovedTheGrade()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");

        // Somebody else's decision, not committed yet: it holds the boulder and has moved it to 6B.
        await using var deciding = h.CreateContext();
        await using var transaction = await deciding.Database.BeginTransactionAsync();
        await deciding.Boulders.Where(b => b.Id == s.BoulderId).ExecuteUpdateAsync(b => b.SetProperty(x => x.Grade, "6B"));

        var vote = s.As(climber).CastAsync(s.BoulderId, 1, "6A+", new GradeSeen("6A"));
        Assert.NotSame(vote, await Task.WhenAny(vote, Task.Delay(TimeSpan.FromSeconds(1))));
        await transaction.CommitAsync();

        Assert.Equal(GradeVoteService.ChangedMessage, (await Assert.ThrowsAsync<UserFacingException>(() => vote)).Message);
        Assert.Empty(await deciding.GradeVotes.ToListAsync());
    }

    [PostgresFact]
    public async Task TakingAVoteBack_WaitsForARunningDecision()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");
        await s.VoteAsync(climber, "6B");

        await using var deciding = h.CreateContext();
        await using var transaction = await deciding.Database.BeginTransactionAsync();
        await GradeVoteQuery.LockBoulderAsync(deciding, s.BoulderId);
        await GradeVoteQuery.SettleAsync(deciding, s.BoulderId, lap: 1);

        // The decision has read the vote and not saved it yet.
        var withdrawal = s.As(climber).WithdrawAsync(s.BoulderId, 1);
        Assert.NotSame(withdrawal, await Task.WhenAny(withdrawal, Task.Delay(TimeSpan.FromSeconds(1))));
        await deciding.SaveChangesAsync();
        await transaction.CommitAsync();

        await withdrawal;
        Assert.Empty(await deciding.GradeVotes.AsNoTracking().ToListAsync());
    }

    [PostgresFact]
    public async Task AGradeChangedInTheForm_WaitsForAVoteBeingTakenBack_AndIsSaved()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        await s.VoteAsync(await s.ClimberAsync("climber"), "6B");

        await using var withdrawing = h.CreateContext();
        await using var transaction = await withdrawing.Database.BeginTransactionAsync();
        await GradeVoteQuery.LockBoulderAsync(withdrawing, s.BoulderId);
        await withdrawing.GradeVotes.ExecuteDeleteAsync();

        h.ActingUser = s.Setter;
        var saved = h.BoulderService.ReviseBoulderAsync(s.BoulderId, updatedHolds: null, grade: "6B");
        Assert.NotSame(saved, await Task.WhenAny(saved, Task.Delay(TimeSpan.FromSeconds(1))));
        await transaction.CommitAsync();

        await saved;
        Assert.Equal("6B", (await s.BoulderAsync()).Grade);
    }

    [PostgresFact]
    public async Task TheStatistics_ReadTheVotes()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var s = await GradeVoteScenario.SeedAsync(h, "6A", ["6B"]);
        var climber = await s.ClimberAsync("climber");
        await s.VoteAsync(climber, "6B");

        Assert.Equal((6165, "6A"), await s.PointsAsync(climber));
    }

    [PostgresFact]
    public async Task EveryOpenProposal_BecomesAVoteWithoutALog_InBetweenGradesIncluded_AndADecidedOneDoesNot()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddGradeVotes));
        var setter = await PersonAsync(database, "setter");
        var other = await PersonAsync(database, "other");
        var wall = await PostgresRows.InsertAsync(database.ConnectionString, "Walls", ("Name", "W"), ("OwnerId", setter));
        var open = await ProposalAsync(database, wall, setter, other, "6B", resolved: false);
        await ProposalAsync(database, wall, setter, other, "6B", resolved: true);
        var own = await ProposalAsync(database, wall, setter, setter, "6C", resolved: false);
        var between = await ProposalAsync(database, wall, setter, other, "6B+/6C", resolved: false);
        var betweenInV = await ProposalAsync(database, wall, setter, other, "V4+/5", resolved: false);
        var noGrade = await ProposalAsync(database, wall, setter, other, "hard", resolved: false);

        await PostgresMigrationTests.MigrateToAsync(database, nameof(AddGradeVotes));

        var votes = await PostgresRows.QueryAsync(
            database.ConnectionString,
            "SELECT \"Id\", \"UserId\", \"Grade\", \"Against\", \"FromProposal\", \"Settled\", \"Lap\" FROM \"GradeVotes\"",
            r => (r.GetGuid(0), (r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetBoolean(4), r.GetBoolean(5), r.GetInt32(6))));
        var expected = new Dictionary<Guid, (Guid, string, string, bool, bool, int)>
        {
            [open] = (other, "6B", "6A", true, false, 1),
            [own] = (setter, "6C", "6A", true, false, 1),
            [between] = (other, "6B+/6C", "6A", true, false, 1),
            [betweenInV] = (other, "V4+/5", "6A", true, false, 1),
            [noGrade] = (other, "hard", "6A", true, false, 1),
        };
        Assert.Equal(expected, votes.ToDictionary(v => v.Item1, v => v.Item2));
    }

    private static Task<Guid> PersonAsync(PostgresTestDatabase database, string name) =>
        PostgresRows.InsertAsync(database.ConnectionString, "Users", ("Identifier", name), ("DisplayName", name));

    private static async Task<Guid> ProposalAsync(PostgresTestDatabase database, Guid wall, Guid setter, Guid by, string grade, bool resolved)
    {
        var boulder = await PostgresRows.InsertAsync(
            database.ConnectionString, "Boulders", ("Name", "B"), ("WallId", wall), ("CreatedByUserId", setter), ("Grade", "6A"));
        return await PostgresRows.InsertAsync(
            database.ConnectionString, "GradeProposals", ("BoulderId", boulder), ("ProposedByUserId", by), ("ProposedGrade", grade), ("IsResolved", resolved));
    }
}
