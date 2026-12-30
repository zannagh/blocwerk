// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>The days of a setting plan, for the cards and pages that show only the day.</summary>
public static class PublicSettingPlan
{
    /// <summary>Whether somebody without an account reads the days. The one place that decides it.</summary>
    public const bool ShownToVisitors = true;

    /// <summary>The next reset of each open section of a gym that is not hidden. Every condition is stated here.</summary>
    internal static async Task<Dictionary<Guid, DateOnly>> DaysAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct) =>
        await (
            from plan in db.SectionResetPlans.AsNoTracking()
            join wall in db.Walls.IgnoreQueryFilters() on plan.SectionId equals wall.Id
            where wall.GymId == gymId && !wall.Gym!.IsHidden && wall.Kind == WallKind.Section && wall.IsActive
            select new { plan.SectionId, plan.Day }).ToDictionaryAsync(p => p.SectionId, p => p.Day, ct);
}
