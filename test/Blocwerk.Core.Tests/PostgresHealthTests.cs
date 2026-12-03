// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests;

/// <summary>Health times on PostgreSQL: the migrated schema, offsets, and a send beside an opt-out.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresHealthTests
{
    [PostgresFact]
    public async Task ASendBesideAnOptOut_LeavesNothingBehind()
    {
        using var w = await SessionHistoryWorld.CreateAsync(PostgresTestDatabase.Create());
        var id = await w.ClimbAsync();
        var start = SessionHistoryWorld.Evening.ToOffset(TimeSpan.FromHours(1));

        for (var round = 0; round < 15; round++)
        {
            await w.Health().SetOptInAsync(true);
            var send = w.SendAsync(id, start, start.AddMinutes(60 + round), effort: 5);
            var optOut = w.Health().SetOptInAsync(false);
            await Task.WhenAll(send, optOut);

            var activity = await w.ActivityAsync(id);
            Assert.Null(activity.HealthStart);
            Assert.Null(activity.Effort);
        }
    }

    [PostgresFact]
    public async Task ASendAndItsRepeat_AreOneChange()
    {
        using var w = await SessionHistoryWorld.CreateAsync(PostgresTestDatabase.Create());
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        var end = SessionHistoryWorld.Evening.AddHours(1);
        var before = (await w.ActivityAsync(id)).Revision;

        await Task.WhenAll(
            w.SendAsync(id, SessionHistoryWorld.Evening, end, effort: 4),
            w.SendAsync(id, SessionHistoryWorld.Evening, end, effort: 4));

        Assert.IsType<NoContentResult>(await w.SendAsync(id, SessionHistoryWorld.Evening, end, effort: 4));
        Assert.Equal(before + 1, (await w.ActivityAsync(id)).Revision);
    }
}
