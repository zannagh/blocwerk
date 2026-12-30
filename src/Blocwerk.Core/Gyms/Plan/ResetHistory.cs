// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>
/// The resets of a gym's sections that still hold: the gym's log has their times, and a section's archived boulders carry
/// them. One that was undone has no boulder left and so is not seen.
/// </summary>
internal sealed class ResetHistory
{
    private readonly ILookup<Guid, (DateTimeOffset At, DateOnly Day, bool ByPlan, int Boulders)> resets;
    private readonly IReadOnlyList<(string Details, DateTimeOffset At)> undone;

    private ResetHistory(
        ILookup<Guid, (DateTimeOffset At, DateOnly Day, bool ByPlan, int Boulders)> resets,
        IReadOnlyList<(string Details, DateTimeOffset At)> undone)
    {
        this.resets = resets;
        this.undone = undone;
    }

    // The log alone: no boulder is looked at.
    public static async Task<bool> ByPlanOnDayAsync(
        BlocwerkDbContext db, Guid gymId, TimeZoneInfo zone, DateOnly day, CancellationToken ct)
    {
        var times = await db.GymLog.AsNoTracking()
            .Where(e => e.GymId == gymId && e.Type == GymLogType.SectionReset && e.ActorId == Guid.Empty)
            .Select(e => e.Timestamp).ToListAsync(ct);
        return times.Exists(at => DateOnly.FromDateTime(SettingPlanTime.Local(at, zone)) == day);
    }

    public static async Task<ResetHistory> ReadAsync(
        BlocwerkDbContext db, Guid gymId, Guid[] sectionIds, TimeZoneInfo zone, CancellationToken ct)
    {
        var entries = await db.GymLog.AsNoTracking()
            .Where(e => e.GymId == gymId && (e.Type == GymLogType.SectionReset || e.Type == GymLogType.SectionResetUndone))
            .Select(e => new { e.Type, e.ActorId, e.Timestamp, e.Details }).ToListAsync(ct);
        var byPlan = entries.Where(e => e.Type == GymLogType.SectionReset)
            .GroupBy(e => e.Timestamp).ToDictionary(g => g.Key, g => g.Any(e => e.ActorId == Guid.Empty));
        var gone = await db.Boulders.IgnoreQueryFilters().AsNoTracking()
            .Where(b => sectionIds.Contains(b.WallId) && b.IsArchived && b.ArchivedAt != null)
            .GroupBy(b => new { b.WallId, b.ArchivedAt })
            .Select(g => new { g.Key.WallId, g.Key.ArchivedAt, Count = g.Count() }).ToListAsync(ct);
        var resets = gone.Where(g => byPlan.ContainsKey(g.ArchivedAt!.Value))
            .ToLookup(
                g => g.WallId,
                g => (At: g.ArchivedAt!.Value,
                    Day: DateOnly.FromDateTime(SettingPlanTime.Local(g.ArchivedAt!.Value, zone)),
                    ByPlan: byPlan[g.ArchivedAt!.Value],
                    Boulders: g.Count));
        return new ResetHistory(
            resets,
            [.. entries.Where(e => e.Type == GymLogType.SectionResetUndone).Select(e => (e.Details ?? string.Empty, e.Timestamp))]);
    }

    // Only while the plan's reset is the section's last one: an undo takes back the last one.
    public int ByPlanOn(Guid sectionId, DateOnly day)
    {
        var last = resets[sectionId].OrderByDescending(r => r.At).FirstOrDefault();
        return last.ByPlan && last.Day == day ? last.Boulders : 0;
    }

    // None after an undo: the plan changed.
    public ResetSuggestion? Suggest(Guid sectionId, string name, DateOnly today)
    {
        var last = resets[sectionId].OrderByDescending(r => r.At).Take(2).ToList();
        if (last.Count < 2 || undone.Any(u => u.At > last[0].At && u.Details.EndsWith($" in {name}", StringComparison.Ordinal)))
        {
            return null;
        }

        var between = last[0].Day.DayNumber - last[1].Day.DayNumber;
        var next = last[0].Day.AddDays(between);
        return between >= 7 && next > today ? new ResetSuggestion(next, (between + 3) / 7) : null;
    }
}
