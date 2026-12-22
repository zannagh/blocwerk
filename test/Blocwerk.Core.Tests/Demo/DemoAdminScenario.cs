// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Demo;
using Blocwerk.Core.Enums;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>The demo admin service over a seeded source wall, with the wall's owner made an app admin.</summary>
internal static class DemoAdminScenario
{
    public static async Task<(DemoSourceScenario Source, IDemoAdminService Demos)> SeedAsync(WallTestHarness h, bool ownerIsAppAdmin = true)
    {
        var source = await DemoSourceScenario.SeedAsync(h);
        if (ownerIsAppAdmin)
        {
            await using var db = h.CreateContext();
            (await db.Users.FindAsync(h.Owner.Id))!.Role = IdentityRole.Admin;
            await db.SaveChangesAsync();
        }

        return (source, Service(h));
    }

    public static IDemoAdminService Service(WallTestHarness h) =>
        new DemoAdminService(h.RootContextFactory, h.CurrentUser, new DemoWallCopy(h.RootContextFactory, h.BetaStorage, NullLogger<DemoWallCopy>.Instance));
}
