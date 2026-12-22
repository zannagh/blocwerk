// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Migrations;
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

        Assert.Equal(GradeVoteService.ChangedMessage, (await Assert.ThrowsAsync<InvalidOperationException>(() => vote)).Message);
        Assert.Empty(await deciding.GradeVotes.ToListAsync());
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
    public async Task OpenProposals_BecomeVotesWithoutALog_AndASettersOrADecidedOneDoesNot()
    {
        using var database = PostgresTestDatabase.CreateEmpty();
        await PostgresMigrationTests.MigrateBeforeAsync(database, nameof(AddGradeVotes));
        var setter = await PersonAsync(database, "setter");
        var other = await PersonAsync(database, "other");
        var wall = await PostgresRows.InsertAsync(database.ConnectionString, "Walls", ("Name", "W"), ("OwnerId", setter));
        var open = await ProposalAsync(database, wall, setter, other, "6B", resolved: false);
        await ProposalAsync(database, wall, setter, other, "6B", resolved: true);
        await ProposalAsync(database, wall, setter, setter, "6B", resolved: false);
        await ProposalAsync(database, wall, setter, other, "hard", resolved: false);
        var inV = await ProposalAsync(database, wall, setter, other, "V4-", resolved: false);

        await PostgresMigrationTests.MigrateToAsync(database, nameof(AddGradeVotes));

        var votes = await PostgresRows.QueryAsync(
            database.ConnectionString,
            "SELECT \"Id\", \"UserId\", \"Grade\", \"Against\", \"FromProposal\", \"Settled\", \"Lap\" FROM \"GradeVotes\" ORDER BY \"Grade\"",
            r => (r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetBoolean(4), r.GetBoolean(5), r.GetInt32(6)));
        Assert.Equal([(open, other, "6B", "6A", true, false, 1), (inV, other, "V4-", "6A", true, false, 1)], votes);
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
