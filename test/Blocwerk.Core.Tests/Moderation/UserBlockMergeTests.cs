// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>Blocks survive linking accounts, and the Blocked filter never narrows a job; on SQLite and on PostgreSQL.</summary>
public sealed class UserBlockMergeTests
{
    [Fact]
    public async Task BlocksFollowTheMergeBothWays()
    {
        using var h = new WallTestHarness();
        await UserBlockMergeChecks.BlocksFollowTheMergeBothWays(h);
    }

    [Fact]
    public async Task AMergeByATargetWhoBlockedTheSource_MovesTheSourcesRows()
    {
        using var h = new WallTestHarness();
        await UserBlockMergeChecks.AMergeByATargetWhoBlockedTheSource_MovesTheSourcesRows(h);
    }

    [Fact]
    public async Task TheFilter_HidesFromTheBlockerOnly_AndNeverFromAJob()
    {
        using var h = new WallTestHarness();
        await UserBlockMergeChecks.TheFilter_HidesFromTheBlockerOnly_AndNeverFromAJob(h);
    }

    [PostgresFact]
    [Trait("Db", "Postgres")]
    public async Task OnPostgres_BlocksFollowTheMergeBothWays()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await UserBlockMergeChecks.BlocksFollowTheMergeBothWays(h);
    }

    [PostgresFact]
    [Trait("Db", "Postgres")]
    public async Task OnPostgres_AMergeByATargetWhoBlockedTheSource_MovesTheSourcesRows()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await UserBlockMergeChecks.AMergeByATargetWhoBlockedTheSource_MovesTheSourcesRows(h);
    }

    [PostgresFact]
    [Trait("Db", "Postgres")]
    public async Task OnPostgres_TheFilter_HidesFromTheBlockerOnly_AndNeverFromAJob()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await UserBlockMergeChecks.TheFilter_HidesFromTheBlockerOnly_AndNeverFromAJob(h);
    }
}
