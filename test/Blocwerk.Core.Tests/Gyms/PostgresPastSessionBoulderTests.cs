// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Boulders of a past session on a real PostgreSQL: its transaction, its unique key and the queries it translates.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresPastSessionBoulderTests
{
    [PostgresFact]
    public async Task TheSameRequestSentSeveralTimesAtOnce_MakesOneSession_WithOneLogOfEachBoulder()
    {
        using var kit = await PastBoulderKit.CreateAsync(new WallTestHarness(PostgresTestDatabase.Create()));
        var second = await SectionKit.BoulderAsync(kit.Harness, kit.World);
        for (var round = 0; round < 5; round++)
        {
            var key = Guid.NewGuid();
            var type = round == 0 ? AttemptType.Attempt : AttemptType.Send;

            var sent = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(
                () => kit.AddAsync(key, (kit.World.BoulderId, type), (second, type)))));

            Assert.Single(sent.Select(s => s.Id).Distinct());
            Assert.Equal(round + 1, await kit.SessionCountAsync());

            // The tries of the first round, the sends of the second, and nothing twice after that.
            Assert.Equal(round == 0 ? 2 : 4, (await kit.LogsAsync()).Count);
        }

        Assert.Equal(2, (await kit.OfferedAsync()).Count);
    }
}
