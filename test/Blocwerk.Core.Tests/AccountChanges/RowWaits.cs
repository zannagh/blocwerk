// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>Waits until other connections of a Postgres test database wait for a lock.</summary>
internal static class RowWaits
{
    /// <summary>Returns once <paramref name="count"/> connections wait.</summary>
    public static async Task UntilAsync(WallTestHarness h, int count)
    {
        for (var i = 0; i < 300; i++)
        {
            if (await CountAsync(h) == count)
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"{count} request(s) never waited for the account's row.");
    }

    /// <summary>Returns once a connection waits, or once <paramref name="work"/> ended without waiting.</summary>
    public static async Task UntilOneOrDoneAsync(WallTestHarness h, Task work)
    {
        for (var i = 0; i < 300; i++)
        {
            if (work.IsCompleted || await CountAsync(h) > 0)
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail("The request neither waited for a lock nor ended.");
    }

    private static async Task<int> CountAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.Database
            .SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'")
            .SingleAsync();
    }
}
