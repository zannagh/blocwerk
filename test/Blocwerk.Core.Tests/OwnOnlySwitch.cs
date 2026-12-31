// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>Switches "only my own runners" on a wall of a test.</summary>
internal static class OwnOnlySwitch
{
    public static async Task SetAsync(WallTestHarness h, Guid wallId, bool on = true)
    {
        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).ExecuteUpdateAsync(s => s.SetProperty(w => w.OnlyOwnRunners, on));
    }
}
