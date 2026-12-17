// <copyright file="WallFirstSetup.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Refresh;

/// <summary>
/// Whether a wall's update in review is its first setup: nothing live exists yet. Generation 0 alone is not enough (a wall
/// made from a photo has its holds at generation 0), so it also needs no wall or panel photo, no live holds (an update's
/// staged holds are numbered one above the live generation, so they do not count) and no boulders.
/// </summary>
public static class WallFirstSetup
{
    public static Task<bool> IsFirstSetupAsync(BlocwerkDbContext db, Guid wallId) =>
        db.Walls.IgnoreQueryFilters().AnyAsync(w =>
            w.Id == wallId
            && w.CurrentGeneration == 0
            && w.Photo == null
            && !db.WallPanels.IgnoreQueryFilters().Any(p => p.WallId == wallId && p.Photo != null)
            && !db.Holds.IgnoreQueryFilters().Any(h => h.WallId == wallId && h.Generation <= 0)
            && !db.Boulders.IgnoreQueryFilters().Any(b => b.WallId == wallId));
}
