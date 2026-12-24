// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Helpers;

/// <summary>How many boulders, tries, hangboard sessions and pull-up sessions some activities hold.</summary>
internal sealed class ActivityItemCounts
{
    private readonly Dictionary<Guid, int> boulders;
    private readonly Dictionary<Guid, int> attempts;
    private readonly Dictionary<Guid, int> hangboard;
    private readonly Dictionary<Guid, int> pullups;

    private ActivityItemCounts(
        Dictionary<Guid, int> boulders, Dictionary<Guid, int> attempts, Dictionary<Guid, int> hangboard, Dictionary<Guid, int> pullups)
    {
        this.boulders = boulders;
        this.attempts = attempts;
        this.hangboard = hangboard;
        this.pullups = pullups;
    }

    public static async Task<ActivityItemCounts> LoadAsync(BlocwerkDbContext db, List<Guid> ids, CancellationToken ct = default)
    {
        var climbed = await db.Attempts
            .Where(a => a.ActivityId != null && ids.Contains(a.ActivityId.Value))
            .GroupBy(a => a.ActivityId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Select(x => x.BoulderId).Distinct().Count(), Tries = g.Sum(x => x.Laps ?? 1) })
            .ToListAsync(ct);
        var boulders = climbed.ToDictionary(x => x.Id, x => x.Count);
        var attempts = climbed.ToDictionary(x => x.Id, x => x.Tries);

        // Imported sessions carry no native attempts; their climbs are the external ascents.
        var ascents = await db.ExternalAscents
            .Where(a => a.ActivityId != null && ids.Contains(a.ActivityId.Value))
            .GroupBy(a => a.ActivityId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        foreach (var (id, count) in ascents)
        {
            boulders[id] = boulders.GetValueOrDefault(id) + count;
            attempts[id] = attempts.GetValueOrDefault(id) + count;
        }

        // So are the climbs logged by grade in a gym.
        var gym = await db.GymAscents
            .Where(a => a.ActivityId != null && ids.Contains(a.ActivityId.Value))
            .GroupBy(a => a.ActivityId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        foreach (var (id, count) in gym)
        {
            boulders[id] = boulders.GetValueOrDefault(id) + count;
            attempts[id] = attempts.GetValueOrDefault(id) + count;
        }

        var hangboard = await db.HangboardSessions
            .Where(h => h.ActivityId != null && ids.Contains(h.ActivityId.Value))
            .GroupBy(h => h.ActivityId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct);

        var pullups = await db.PullupSessions
            .Where(p => p.ActivityId != null && ids.Contains(p.ActivityId.Value))
            .GroupBy(p => p.ActivityId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct);

        return new ActivityItemCounts(boulders, attempts, hangboard, pullups);
    }

    public int Boulders(Guid activityId) => boulders.GetValueOrDefault(activityId);

    /// <summary>Everything climbed or tried: each logged try, each lap, and one for each climb logged by grade or imported.</summary>
    public int Attempts(Guid activityId) => attempts.GetValueOrDefault(activityId);

    public int Hangboard(Guid activityId) => hangboard.GetValueOrDefault(activityId);

    public int Pullups(Guid activityId) => pullups.GetValueOrDefault(activityId);
}
