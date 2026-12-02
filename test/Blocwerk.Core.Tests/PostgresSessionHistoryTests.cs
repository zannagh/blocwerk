// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests;

/// <summary>The session history on PostgreSQL: the migrated schema, and two finishes at the same moment.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresSessionHistoryTests
{
    [PostgresFact]
    public async Task TwoFinishesAtOnce_MakeOneEntry()
    {
        using var w = await SessionHistoryWorld.CreateAsync(PostgresTestDatabase.Create());

        for (var round = 0; round < 10; round++)
        {
            var session = await w.StartAsync();
            w.Clock.Advance(TimeSpan.FromHours(1));

            var finished = await Task.WhenAll(w.Sessions.FinishSessionAsync(session.Id), w.Sessions.FinishSessionAsync(session.Id));

            Assert.Equal(finished[0]!.ActivityId, finished[1]!.ActivityId);
            Assert.Equal(round + 1, (await w.ActivitiesAsync()).Count);
            w.Clock.Advance(TimeSpan.FromHours(5));
            w.Clock.Advance(TimeSpan.FromDays(1));
        }
    }
}
