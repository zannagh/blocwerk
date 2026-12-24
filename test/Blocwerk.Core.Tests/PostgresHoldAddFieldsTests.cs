// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests;

/// <summary>A new hold's control points, name and kickboard mark on PostgreSQL, where the points are a JSON column.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresHoldAddFieldsTests
{
    [PostgresFact]
    public async Task AnAddedHold_IsStoredAsAnUpdateStoresIt()
    {
        using var f = new PanelCropFixture(PostgresTestDatabase.Create());
        await HoldAddScenario.AnAddedHoldIsStoredAsAnUpdateStoresItAsync(f);
    }
}
