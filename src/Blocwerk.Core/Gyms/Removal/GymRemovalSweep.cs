// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Removal;

/// <summary>Drops what a deleted gym still held for climbs that are gone by now: bare boulders, then empty sections.</summary>
internal static class GymRemovalSweep
{
    public static async Task RunAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var sections = await db.Walls.IgnoreQueryFilters()
            .Where(w => w.Kind == WallKind.Section && db.Gyms.IgnoreQueryFilters().Any(g => g.Id == w.GymId && g.RemovedAt != null))
            .Select(w => w.Id).ToListAsync(ct);
        if (sections.Count == 0)
        {
            return;
        }

        await GymRemovalBoulders.DeleteUnloggedAsync(db, sections, ct);
        await GymRemovalSections.DeleteEmptyAsync(db, sections, ct);
    }
}
