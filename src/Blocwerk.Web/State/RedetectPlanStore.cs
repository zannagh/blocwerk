// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;

namespace Blocwerk.Web.State;

/// <summary>
/// Re-detect plans asked for over the API, from their run to their apply: the web keeps the plan in the page, an app has
/// no page on the server. In memory, for <see cref="Lifetime"/> from when the plan is ready, for the user who asked and
/// its panel only; a restart forgets them and the app plans again. One per user and panel (a newer one cancels and
/// replaces it), at most <see cref="MaxPlansPerUser"/> per user (that user's oldest goes first, cancelled), so one user's
/// plans never push out another's.
/// </summary>
public sealed class RedetectPlanStore(TimeProvider? clock = null)
{
    /// <summary>How long a plan is kept.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    /// <summary>The most plans kept at once for one user.</summary>
    public const int MaxPlansPerUser = 10;

    private readonly ConcurrentDictionary<Guid, RedetectPlanEntry> plans = new();

    /// <summary>The clock plans expire by.</summary>
    public TimeProvider Time { get; } = clock ?? TimeProvider.System;

    /// <summary>Keeps a new, running plan; cancels and drops the user's earlier one for the panel. Returns its id.</summary>
    public (Guid Id, RedetectPlanEntry Entry) Add(Guid userId, Guid wallId, Guid panelId)
    {
        var now = Time.GetUtcNow();
        foreach (var (id, entry) in plans)
        {
            if (entry.ExpiresAt <= now || (entry.UserId == userId && entry.PanelId == panelId))
            {
                Drop(id);
            }
        }

        var own = plans.Where(p => p.Value.UserId == userId).OrderBy(p => p.Value.ExpiresAt).ToList();
        foreach (var (id, _) in own.Take(Math.Max(0, own.Count - MaxPlansPerUser + 1)))
        {
            Drop(id);
        }

        var added = new RedetectPlanEntry(userId, wallId, panelId, now + Lifetime);
        var planId = Guid.NewGuid();
        plans[planId] = added;
        return (planId, added);
    }

    /// <summary>The plan, when it is <paramref name="userId"/>'s, of this wall and panel, and not expired; else null.</summary>
    public RedetectPlanEntry? Find(Guid planId, Guid userId, Guid wallId, Guid panelId) =>
        plans.TryGetValue(planId, out var entry)
        && entry.UserId == userId
        && entry.WallId == wallId
        && entry.PanelId == panelId
        && entry.ExpiresAt > Time.GetUtcNow()
            ? entry
            : null;

    /// <summary>The user's plan for the panel whose run has not ended yet, if there is one.</summary>
    public RedetectPlanEntry? Unfinished(Guid userId, Guid panelId) =>
        plans.Values.FirstOrDefault(e => e.UserId == userId && e.PanelId == panelId && !e.Done.IsCompleted);

    /// <summary>Cancels (if running) and forgets the plan; only its owner's.</summary>
    public void Remove(Guid planId, Guid userId)
    {
        if (plans.TryGetValue(planId, out var entry) && entry.UserId == userId)
        {
            Drop(planId);
        }
    }

    /// <summary>True while the plan is kept (whoever's it is).</summary>
    internal bool Contains(Guid planId) => plans.ContainsKey(planId);

    private void Drop(Guid planId)
    {
        if (plans.TryRemove(planId, out var entry))
        {
            entry.Cancellation.Cancel();
        }
    }
}
