// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests;

/// <summary>A hold's name over 64 characters on PostgreSQL, whose column takes no more (SQLite's takes any).</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresHoldNameTooLongTests
{
    [PostgresFact]
    public async Task InABatch_OnlyTheHoldsWithTooLongANameAreLeftOut()
    {
        using var f = new PanelCropFixture(PostgresTestDatabase.Create());
        await HoldNameScenario.OnlyTheHoldsWithTooLongANameAreLeftOutAsync(f);
    }
}
