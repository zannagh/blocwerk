// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>The level names of a gym's boulders in what somebody climbed.</summary>
public partial class ProgressionService
{
    // "Level 5": these lists mix walls and gyms, where a bare "5" reads as a Font grade.
    // Per boulder, only while its gym's own grades are on; none for a reader who chose the usual scale.
    private static async Task<Dictionary<Guid, string>> LevelNamesAsync(BlocwerkDbContext db, User reader, IReadOnlyList<Attempt> attempts)
    {
        var levelled = attempts.Where(a => a.Boulder.GradeLevelId is not null).DistinctBy(a => a.BoulderId).ToList();
        if (reader.PrefersUsualScaleInGyms || levelled.Count == 0)
        {
            return [];
        }

        var ids = levelled.Select(a => a.Boulder.GradeLevelId!.Value).Distinct().ToList();
        var names = await db.GymGradeLevels.IgnoreQueryFilters().AsNoTracking()
            .Where(l => ids.Contains(l.Id) && l.Gym!.UsesGradeLevels)
            .ToDictionaryAsync(l => l.Id, l => l.Name);
        return levelled.Where(a => names.ContainsKey(a.Boulder.GradeLevelId!.Value))
            .ToDictionary(a => a.BoulderId, a => $"Level {names[a.Boulder.GradeLevelId!.Value]}");
    }
}
