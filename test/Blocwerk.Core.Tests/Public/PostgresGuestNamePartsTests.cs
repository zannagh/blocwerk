// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.Public;

/// <summary>The names around all walls of a part (<see cref="Blocwerk.Core.Public.GuestNameParts"/>), read by PostgreSQL.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresGuestNamePartsTests
{
    [PostgresFact]
    public async Task AHiddenAccount_ThatOnlyClimbedAtOneWall_KeepsItsNameFromBoth()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await GuestNamePartsTests.HiddenAccountAsync(h);
    }
}
