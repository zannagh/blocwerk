// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.Demo;

/// <summary>A demo refresh's clear on a real PostgreSQL, where its bulk updates run as the server's own SQL.</summary>
[Trait("Db", "Postgres")]
public class PostgresDemoRefreshTests
{
    [PostgresFact]
    public async Task AGhostActivityThatAlsoGroupsATickElsewhere_Stays_AndMovesOffTheDemo()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await DemoRefreshAfterRestartTests.GhostActivityMovesOffTheDemoAsync(h);
    }
}
