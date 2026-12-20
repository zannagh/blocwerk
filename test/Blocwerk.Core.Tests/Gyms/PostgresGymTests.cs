// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The gym rules whose queries the database translates (the wall filter, the public predicate, the search), on a real PostgreSQL built by the migrations.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresGymTests
{
    [PostgresFact]
    public async Task AGymRole_IsTheSameRoleOnTheGymsWall() =>
        await GymWallAccessTests.GymRolesReachTheWallAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [PostgresFact]
    public async Task AGymsWall_IsPublicWithoutItsFlag() =>
        await GymWallAccessTests.GymWallIsPublicAsync(new WallTestHarness(PostgresTestDatabase.Create()));
}
