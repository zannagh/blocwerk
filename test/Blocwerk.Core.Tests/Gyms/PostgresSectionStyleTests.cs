// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.Gyms.StyleKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Two votes at once on a real PostgreSQL.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresSectionStyleTests
{
    [PostgresFact]
    public async Task TwoSendsOfOnePersonsVote_WaitForTheBoulder_AndLeaveOneRow()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        await using var holding = h.CreateContext();
        await using var transaction = await holding.Database.BeginTransactionAsync();
        await GradeVoteQuery.LockBoulderAsync(holding, w.BoulderId);

        var first = StylesAs(h, w.Moderator).VoteAsync(w.BoulderId, BoulderStyle.Power, BoulderHoldType.None);
        var second = StylesAs(h, w.Moderator).VoteAsync(w.BoulderId, BoulderStyle.Funky, BoulderHoldType.None);
        var both = Task.WhenAll(first, second);
        Assert.NotSame(both, await Task.WhenAny(both, Task.Delay(TimeSpan.FromSeconds(1))));
        await transaction.CommitAsync();

        await both;
        Assert.Single(await RowsAsync(h));
    }
}
