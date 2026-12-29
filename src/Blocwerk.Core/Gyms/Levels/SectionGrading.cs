// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>How a section boulder's level and grade stay together.</summary>
internal static class SectionGrading
{
    /// <summary>
    /// A grade somebody gave a boulder is its own. It keeps its level while that level's range holds it, also while the gym's
    /// grades are off. A wall's boulder, and one without a level while they are off, is left as it is. The caller holds the
    /// boulder's row, which a change of the table takes too.
    /// </summary>
    public static async Task RegradeAsync(BlocwerkDbContext db, Boulder boulder, CancellationToken ct)
    {
        var gym = await db.Walls.IgnoreQueryFilters()
            .Where(w => w.Id == boulder.WallId && w.Kind == WallKind.Section)
            .Join(db.Gyms.IgnoreQueryFilters(), w => w.GymId, g => g.Id, (_, g) => new { g.Id, g.UsesGradeLevels })
            .FirstOrDefaultAsync(ct);
        if (gym is null || (!gym.UsesGradeLevels && boulder.GradeLevelId is null))
        {
            return;
        }

        var levels = await db.GymGradeLevels.AsNoTracking().Where(l => l.GymId == gym.Id).ToListAsync(ct);
        boulder.GradeLevelId = GradeLevelRules.Fit(levels, boulder.Grade, boulder.GradeLevelId)?.Id ?? boulder.GradeLevelId;
        boulder.GradeIsExact = boulder.GradeLevelId is not null;
    }
}
