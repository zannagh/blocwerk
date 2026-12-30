// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>Reading the plan.</summary>
public sealed partial class SettingPlanService
{
    /// <inheritdoc />
    public async Task<GymSettingPlan?> ReadAsync(Guid gymId, bool suggest = false, CancellationToken ct = default)
    {
        if (kiosk?.IsKiosk == true)
        {
            return null;
        }

        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        if (!await GymClimberAccess.MayReadAsync(db, gymId, user.Id, ct))
        {
            return null;
        }

        var gym = await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId)
            .Select(g => new { g.TimeZoneId, g.SettingFinishBy }).SingleAsync(ct);
        var zone = SettingPlanTime.Zone(gym.TimeZoneId) ?? TimeZoneInfo.Utc;
        var today = DateOnly.FromDateTime(SettingPlanTime.Local(clock.GetUtcNow(), zone));
        var runs = await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct);
        var usual = gym.SettingFinishBy ?? SettingPlanTime.UsualFinishBy;
        return new GymSettingPlan(gym.TimeZoneId, usual, runs, today, await SectionsAsync(db, gymId, (zone, today, usual, runs && suggest), ct));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SectionPlanView>> ReadClosedAsync(Guid gymId, CancellationToken ct = default)
    {
        if (kiosk?.IsKiosk == true)
        {
            return [];
        }

        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        if (!await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct))
        {
            return [];
        }

        var usual = await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId).Select(g => g.SettingFinishBy).SingleAsync(ct)
            ?? SettingPlanTime.UsualFinishBy;
        var dated = await (
            from plan in db.SectionResetPlans.AsNoTracking()
            join wall in db.Walls.IgnoreQueryFilters() on plan.SectionId equals wall.Id
            where wall.GymId == gymId && wall.Kind == WallKind.Section && !wall.IsActive
            orderby wall.Name, wall.Id
            select new { wall.Id, wall.Name, plan.Day, plan.FinishBy }).ToListAsync(ct);
        return dated.ConvertAll(d => new SectionPlanView(d.Id, d.Name, d.Day, d.FinishBy, d.FinishBy ?? usual, 0, 0));
    }

    private static async Task<IReadOnlyList<SectionPlanView>> SectionsAsync(
        BlocwerkDbContext db, Guid gymId, (TimeZoneInfo Zone, DateOnly Today, TimeOnly Usual, bool Suggest) at, CancellationToken ct)
    {
        var sections = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.GymId == gymId && w.Kind == WallKind.Section && w.IsActive)
            .OrderBy(w => w.Name).ThenBy(w => w.Id).Select(w => new { w.Id, w.Name }).ToListAsync(ct);
        var ids = sections.Select(s => s.Id).ToArray();
        var plans = await db.SectionResetPlans.AsNoTracking().Where(p => ids.Contains(p.SectionId)).ToDictionaryAsync(p => p.SectionId, ct);
        var standing = await db.Boulders.IgnoreQueryFilters()
            .Where(b => ids.Contains(b.WallId) && !b.IsArchived && !b.IsDraft && b.TakenDown == null)
            .GroupBy(b => b.WallId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        // The history is read only where it shows: in a suggestion, or on a day the plan has reset something.
        var history = (at.Suggest && plans.Count < ids.Length) || await ResetHistory.ByPlanOnDayAsync(db, gymId, at.Zone, at.Today, ct)
            ? await ResetHistory.ReadAsync(db, gymId, ids, at.Zone, ct)
            : null;
        return sections.ConvertAll(s =>
        {
            var plan = plans.GetValueOrDefault(s.Id);
            return new SectionPlanView(
                s.Id,
                s.Name,
                plan?.Day,
                plan?.FinishBy,
                plan?.FinishBy ?? at.Usual,
                history?.ByPlanOn(s.Id, at.Today) ?? 0,
                standing.GetValueOrDefault(s.Id),
                at.Suggest && plan is null ? history?.Suggest(s.Id, s.Name, at.Today) : null);
        });
    }
}
